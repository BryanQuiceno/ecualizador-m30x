/*
	Derivado de Equalizer APO 1.4.2 (EqualizerAPO.cpp, ClassFactory.cpp y DllMain.cpp).
	Copyright (C) 2012  Jonas Thedering
	Modificado el 28/12/2026 por Bryan Quiceno: un solo filtro de salida, sin complementos VST,
	sin lectura del registro, sin filtros encadenados y sin registro de depuración.

	This program is free software; you can redistribute it and/or modify it under the terms of the
	GNU General Public License as published by the Free Software Foundation; either version 2 of the
	License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY. See LICENSE.
*/
// =======================================
// filtro / infraestructura — ADAPTADOR DE WINDOWS: el objeto que carga el motor de sonido (APO)
// =======================================
//
// Traduce lo que pide Windows a la Cadena del dominio. INVARIANTES:
//  - No carga ninguna DLL ni abre conexiones; el único fichero que toca es el del ajuste, en lectura.
//  - Entrada y salida con el mismo formato (lo exige APO_FLAG_DEFAULT): el filtro no mezcla canales.
//  - Un búfer marcado como silencio sale como silencio.
//  - El identificador CLSID_FILTRO es la identidad en el registro: si cambia, el desinstalador de
//    una versión anterior dejaría de encontrarlo. También está en instalador/comun.ps1.

#include <initguid.h>
#include "vigia-del-ajuste.h"
#include "../dominio/ajustar.h"
#include <Unknwn.h>
#include <mmreg.h>
#include <audioenginebaseapo.h>
#include <BaseAudioProcessingObject.h>
#include <new>

#ifndef CARPETA_DEL_AJUSTE
#define CARPETA_DEL_AJUSTE L"C:\\ProgramData\\Ecualizador M30x"
#endif

// {5B0E6C0D-7C39-4B5E-9C59-6D3A30D1E2F7}
DEFINE_GUID(CLSID_FILTRO, 0x5b0e6c0d, 0x7c39, 0x4b5e, 0x9c, 0x59, 0x6d, 0x3a, 0x30, 0xd1, 0xe2, 0xf7);
#define TEXTO_CLSID L"{5B0E6C0D-7C39-4B5E-9C59-6D3A30D1E2F7}"
#define CLAVE_CLSID L"SOFTWARE\\Classes\\CLSID\\" TEXTO_CLSID

// PKEY_AudioEndpoint_GUID (mmdeviceapi.h): el nombre que da Windows a cada salida.
static const PROPERTYKEY CLAVE_DE_LA_SALIDA = {{0x1da5d803, 0xd492, 0x4edd, {0x8c, 0x23, 0xe0, 0xc0, 0xff, 0xee, 0x7f, 0x0e}}, 4};
static HINSTANCE modulo;
static long objetosVivos = 0, cerrojosDeFabrica = 0;

// Identidad propia del objeto cuando Windows lo mete dentro de otro (agregación COM).
struct IUnknownPropio
{
	virtual HRESULT __stdcall PropioQueryInterface(const IID& iid, void** salida) = 0;
	virtual ULONG __stdcall PropioAddRef() = 0;
	virtual ULONG __stdcall PropioRelease() = 0;
};

class FiltroWindows : public CBaseAudioProcessingObject, public IAudioSystemEffects, public IUnknownPropio
{
public:
	static const CRegAPOProperties<1> propiedades;

	explicit FiltroWindows(IUnknown* contenedor)
		: CBaseAudioProcessingObject(propiedades), vigia(CARPETA_DEL_AJUSTE, L"ajuste.txt")
	{
		this->contenedor = contenedor ? contenedor : reinterpret_cast<IUnknown*>(static_cast<IUnknownPropio*>(this));
		InterlockedIncrement(&objetosVivos);
	}
	virtual ~FiltroWindows() { vigia.parar(); InterlockedDecrement(&objetosVivos); }

	HRESULT __stdcall QueryInterface(const IID& iid, void** salida) override { return contenedor->QueryInterface(iid, salida); }
	ULONG __stdcall AddRef() override { return contenedor->AddRef(); }
	ULONG __stdcall Release() override { return contenedor->Release(); }

	HRESULT __stdcall PropioQueryInterface(const IID& iid, void** salida) override
	{
		if (!salida) return E_POINTER;
		if (iid == __uuidof(IUnknown)) *salida = static_cast<IUnknownPropio*>(this);
		else if (iid == __uuidof(IAudioProcessingObject)) *salida = static_cast<IAudioProcessingObject*>(this);
		else if (iid == __uuidof(IAudioProcessingObjectRT)) *salida = static_cast<IAudioProcessingObjectRT*>(this);
		else if (iid == __uuidof(IAudioProcessingObjectConfiguration)) *salida = static_cast<IAudioProcessingObjectConfiguration*>(this);
		else if (iid == __uuidof(IAudioSystemEffects)) *salida = static_cast<IAudioSystemEffects*>(this);
		else { *salida = nullptr; return E_NOINTERFACE; }
		reinterpret_cast<IUnknown*>(*salida)->AddRef();
		return S_OK;
	}
	ULONG __stdcall PropioAddRef() override { return InterlockedIncrement(&referencias); }
	ULONG __stdcall PropioRelease() override
	{
		long quedan = InterlockedDecrement(&referencias);
		if (quedan == 0) delete this;
		return quedan;
	}

	HRESULT __stdcall Initialize(UINT32 tamano, BYTE* datos) override
	{
		if (!datos && tamano) return E_INVALIDARG;
		if (datos && !tamano) return E_POINTER;
		// En qué salida suena, por si tiene ajuste propio. Sin ese dato usa el común.
		const APOInitSystemEffects* inicio = reinterpret_cast<const APOInitSystemEffects*>(datos);
		if (tamano < sizeof(*inicio) || !inicio->pAPOEndpointProperties) return S_OK;
		PROPVARIANT id; PropVariantInit(&id);
		if (SUCCEEDED(inicio->pAPOEndpointProperties->GetValue(CLAVE_DE_LA_SALIDA, &id)) && id.vt == VT_LPWSTR && id.pwszVal)
			try { vigia.deSalida(id.pwszVal); } catch (...) {}
		PropVariantClear(&id);
		return S_OK;
	}

	HRESULT __stdcall LockForProcess(UINT32 nEntradas, APO_CONNECTION_DESCRIPTOR** entradas,
		UINT32 nSalidas, APO_CONNECTION_DESCRIPTOR** salidas) override
	{
		HRESULT hr = CBaseAudioProcessingObject::LockForProcess(nEntradas, entradas, nSalidas, salidas);
		if (FAILED(hr)) return hr;
		UNCOMPRESSEDAUDIOFORMAT formato;
		hr = salidas[0]->pFormat->GetUncompressedAudioFormat(&formato);
		if (FAILED(hr)) { CBaseAudioProcessingObject::UnlockForProcess(); return hr; }
		canales = formato.dwSamplesPerFrame;
		try { vigia.arrancar(formato.fFramesPerSecond, etapa); cadena.empezar(formato.fFramesPerSecond, canales, etapa); }
		catch (...) { CBaseAudioProcessingObject::UnlockForProcess(); return E_OUTOFMEMORY; }
		return S_OK;
	}

	HRESULT __stdcall UnlockForProcess() override
	{
		vigia.parar();
		return CBaseAudioProcessingObject::UnlockForProcess();
	}

	void __stdcall APOProcess(UINT32, APO_CONNECTION_PROPERTY** entradas, UINT32, APO_CONNECTION_PROPERTY** salidas) override
	{
		const APO_CONNECTION_PROPERTY* entrada = entradas[0];
		APO_CONNECTION_PROPERTY* salida = salidas[0];
		if (entrada->u32BufferFlags != BUFFER_VALID && entrada->u32BufferFlags != BUFFER_SILENT) return;

		if (cadena.admiteCambio() && vigia.recoger(etapa)) cadena.cambiar(etapa);

		UINT32 tramas = entrada->u32ValidFrameCount;
		float* destino = reinterpret_cast<float*>(salida->pBuffer);
		if (entrada->u32BufferFlags == BUFFER_SILENT)
			memset(destino, 0, size_t(tramas) * canales * sizeof(float));
		else
			cadena.procesar(destino, reinterpret_cast<const float*>(entrada->pBuffer), tramas);
		salida->u32ValidFrameCount = tramas;
		salida->u32BufferFlags = entrada->u32BufferFlags;
	}

private:
	long referencias = 1;
	unsigned canales = 0;
	IUnknown* contenedor;
	VigiaDelAjuste vigia;
	Cadena cadena;
	Etapa etapa; // la usa solo el hilo de audio (y LockForProcess antes de que empiece)
};

const CRegAPOProperties<1> FiltroWindows::propiedades(CLSID_FILTRO, L"Ecualizador M30x",
	L"GPL v2+. Deriva de Equalizer APO, (C) Jonas Thedering", 1, 0, __uuidof(IAudioProcessingObject),
	(APO_FLAG)(APO_FLAG_DEFAULT | APO_FLAG_INPLACE));

class Fabrica : public IClassFactory
{
public:
	HRESULT __stdcall QueryInterface(const IID& iid, void** salida) override
	{
		if (!salida) return E_POINTER;
		if (iid != __uuidof(IUnknown) && iid != __uuidof(IClassFactory)) { *salida = nullptr; return E_NOINTERFACE; }
		*salida = static_cast<IClassFactory*>(this);
		AddRef();
		return S_OK;
	}
	ULONG __stdcall AddRef() override { return InterlockedIncrement(&referencias); }
	ULONG __stdcall Release() override
	{
		long quedan = InterlockedDecrement(&referencias);
		if (quedan == 0) delete this;
		return quedan;
	}
	HRESULT __stdcall CreateInstance(IUnknown* contenedor, const IID& iid, void** salida) override
	{
		if (!salida) return E_POINTER;
		*salida = nullptr;
		if (contenedor && iid != __uuidof(IUnknown)) return CLASS_E_NOAGGREGATION;
		try
		{
			FiltroWindows* filtro = new FiltroWindows(contenedor);
			HRESULT hr = filtro->PropioQueryInterface(iid, salida);
			filtro->PropioRelease();
			return hr;
		}
		catch (...) { return E_OUTOFMEMORY; }
	}
	HRESULT __stdcall LockServer(BOOL cerrar) override
	{
		if (cerrar) InterlockedIncrement(&cerrojosDeFabrica); else InterlockedDecrement(&cerrojosDeFabrica);
		return S_OK;
	}
private:
	long referencias = 1;
};

BOOL WINAPI DllMain(HINSTANCE instancia, DWORD motivo, void*)
{
	if (motivo == DLL_PROCESS_ATTACH) { modulo = instancia; DisableThreadLibraryCalls(instancia); }
	return TRUE;
}

STDAPI DllCanUnloadNow() { return objetosVivos == 0 && cerrojosDeFabrica == 0 ? S_OK : S_FALSE; }

STDAPI DllGetClassObject(const CLSID& clsid, const IID& iid, void** salida)
{
	if (clsid != CLSID_FILTRO) return CLASS_E_CLASSNOTAVAILABLE;
	Fabrica* fabrica = new (std::nothrow) Fabrica();
	if (!fabrica) return E_OUTOFMEMORY;
	HRESULT hr = fabrica->QueryInterface(iid, salida);
	fabrica->Release();
	return hr;
}

STDAPI DllUnregisterServer()
{
	RegDeleteTreeW(HKEY_LOCAL_MACHINE, CLAVE_CLSID);
	return UnregisterAPO(CLSID_FILTRO);
}

STDAPI DllRegisterServer()
{
	wchar_t ruta[1024];
	DWORD largo = GetModuleFileNameW(modulo, ruta, 1024);
	if (largo == 0 || largo >= 1024) return E_FAIL;
	HRESULT hr = RegisterAPO(FiltroWindows::propiedades);
	if (FAILED(hr)) return hr;
	const wchar_t nombre[] = L"Ecualizador M30x", hilos[] = L"Both";
	LONG error = RegSetKeyValueW(HKEY_LOCAL_MACHINE, CLAVE_CLSID, nullptr, REG_SZ, nombre, sizeof(nombre));
	if (!error) error = RegSetKeyValueW(HKEY_LOCAL_MACHINE, CLAVE_CLSID L"\\InprocServer32", nullptr, REG_SZ, ruta, (largo + 1) * sizeof(wchar_t));
	if (!error) error = RegSetKeyValueW(HKEY_LOCAL_MACHINE, CLAVE_CLSID L"\\InprocServer32", L"ThreadingModel", REG_SZ, hilos, sizeof(hilos));
	if (error) { DllUnregisterServer(); return HRESULT_FROM_WIN32(error); }
	return S_OK;
}

static bool ajusteDesde(const char* texto, int largo, Ajuste& ajuste)
{
	return texto && largo >= 0 && leerAjuste(std::string(texto, largo), ajuste);
}

// Para la ventana: decibelios (sin el margen) de todo el ajuste, o de una sola banda aunque esté apagada.
// Devuelve 0 si el filtro rechazaría el texto. `margen` y `sonoridad` solo valen para el ajuste entero (banda < 0).
extern "C" __declspec(dllexport) int __stdcall CurvaDelAjuste(const char* texto, int largo, double muestreo, int banda,
	const double* hz, double* db, int puntos, double* margen, double* sonoridad)
{
	static SRWLOCK cerrojo = SRWLOCK_INIT;
	static Taller taller;
	int bien = 0;
	AcquireSRWLockExclusive(&cerrojo);
	try
	{
		Ajuste ajuste;
		if (ajusteDesde(texto, largo, ajuste) && banda < ajuste.cuantas && muestreo >= 8000 && muestreo <= 768000)
		{
			Curva curva;
			curva.muestreo = muestreo;
			if (banda >= 0) curva.secciones = taller.secciones(ajuste.bandas[banda], muestreo, false);
			else curva = calcularCurva(ajuste, muestreo, taller);
			*margen = curva.margenDb;
			*sonoridad = curva.sonoridadDb;
			for (int i = 0; i < puntos; i++) db[i] = curva.sinMargen(hz[i]);
			bien = 1;
		}
	}
	catch (...) {}
	ReleaseSRWLockExclusive(&cerrojo);
	return bien;
}

static void copiarBandas(const Banda* lista, int cuantas, double* bandas)
{
	for (int i = 0; i < cuantas; i++)
	{
		const Banda& b = lista[i];
		const double datos[6] = {double(int(b.forma)), b.hz, b.q, b.db, double(b.pendiente), b.activa ? 1.0 : 0.0};
		memcpy(bandas + i * 6, datos, sizeof(datos));
	}
}

// Para la ventana: lee una capa (0 ecualización, 1 firma, 2 sala) con las MISMAS reglas que el filtro. Devuelve cuántas
// bandas tiene, o -1 si rechazaría el texto. `bandas` necesita sitio para 24 x (forma, hz, q, db, pendiente, activa).
extern "C" __declspec(dllexport) int __stdcall LeerAjuste(const char* texto, int largo, int capa, double* bandas, int* activo)
{
	try
	{
		Ajuste ajuste;
		if (!ajusteDesde(texto, largo, ajuste)) return -1;
		*activo = ajuste.activo ? 1 : 0;
		const Apoyo& apoyo = capa == 1 ? ajuste.firma : ajuste.sala;
		int cuantas = capa == 0 ? ajuste.cuantas : apoyo.cuantas;
		copiarBandas(capa == 0 ? ajuste.bandas : apoyo.bandas, cuantas, bandas);
		return cuantas;
	}
	catch (...) { return -1; }
}

// Para la ventana: las bandas (como mucho `maximas`) que mejor imitan una curva. Devuelve cuántas, o -1 si no puede.
extern "C" __declspec(dllexport) int __stdcall AjustarBandas(const double* hz, const double* db, int puntos, int maximas, double* bandas)
{
	try
	{
		if (puntos < 8 || puntos > 2000 || maximas < 1 || maximas > BANDAS_DE_APOYO) return -1;
		for (int i = 0; i < puntos; i++) if (!(hz[i] >= 1 && hz[i] <= 100000 && std::isfinite(db[i]))) return -1;
		std::vector<Banda> lista = ajustarBandas(std::vector<double>(hz, hz + puntos), std::vector<double>(db, db + puntos), maximas);
		copiarBandas(lista.data(), int(lista.size()), bandas);
		return int(lista.size());
	}
	catch (...) { return -1; }
}

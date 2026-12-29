// =======================================
// filtro / infraestructura — VIGÍA DEL AJUSTE: lee el fichero y entrega los cambios al audio
// =======================================
//
// COMPORTAMIENTO AUTOMÁTICO: mientras suena algo, un hilo propio espera a que cambie la carpeta
// del ajuste (y por si se pierde el aviso, mira cada 2 s). Si el fichero nuevo es válido, deja la
// etapa preparada; si no lo es o no existe, sigue el ajuste anterior.
//
// Una salida con ajuste propio usa «ajuste-{id}.txt»; las demás, «ajuste.txt». Se decide al empezar a sonar y no cambia hasta que para: así,
// el instante en que la ventana sustituye el fichero nunca hace sonar el de otra salida. La ventana sigue la MISMA regla (AlmacenEnDisco).
//
// INVARIANTE: el hilo de audio solo llama a `recoger`, que NUNCA espera (TryAcquire): si justo se
// está escribiendo la etapa, la recoge en el bloque siguiente. El fichero solo se LEE.

#pragma once
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <process.h>
#include "../dominio/cadena.h"

class VigiaDelAjuste
{
public:
	VigiaDelAjuste(const wchar_t* carpeta, const wchar_t* fichero)
		: carpeta(carpeta), comun(std::wstring(carpeta) + L"\\" + fichero), ruta(comun) {}
	~VigiaDelAjuste() { parar(); }

	// `id`: «{…}», como lo nombra Windows. Cualquier otra cosa se ignora: acaba en una ruta.
	void deSalida(const std::wstring& id)
	{
		bool vale = id.size() == 38 && id.front() == L'{' && id.back() == L'}' && id.find_first_not_of(L"0123456789abcdefABCDEF-", 1) == 37;
		propio = vale ? carpeta + L"\\ajuste-" + id + L".txt" : L"";
	}

	// Lee ya el ajuste (para que el primer sonido salga ecualizado) y empieza a vigilar.
	void arrancar(double muestreo, Etapa& inicial)
	{
		parar();
		this->muestreo = muestreo;
		hayPendiente = false;
		ultimaEscritura = {};
		inicial = Etapa();
		ruta = !propio.empty() && (existe(propio) || existe(propio + L".nuevo")) ? propio : comun;
		leerSiCambio(inicial);
		fin = CreateEventW(nullptr, TRUE, FALSE, nullptr);
		if (fin) hilo = reinterpret_cast<HANDLE>(_beginthreadex(nullptr, 0, vigilar, this, 0, nullptr));
	}

	void parar()
	{
		if (hilo) { SetEvent(fin); WaitForSingleObject(hilo, INFINITE); CloseHandle(hilo); hilo = nullptr; }
		if (fin) { CloseHandle(fin); fin = nullptr; }
	}

	bool recoger(Etapa& salida)
	{
		if (!TryAcquireSRWLockExclusive(&cerrojo)) return false;
		bool hay = hayPendiente;
		if (hay) { salida = pendiente; hayPendiente = false; }
		ReleaseSRWLockExclusive(&cerrojo);
		return hay;
	}

private:
	static const DWORD REPASO_MS = 2000;

	static bool existe(const std::wstring& r) { return GetFileAttributesW(r.c_str()) != INVALID_FILE_ATTRIBUTES; }

	bool leerSiCambio(Etapa& salida)
	{
		HANDLE f = CreateFileW(ruta.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
			nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
		if (f == INVALID_HANDLE_VALUE) return false;
		bool nuevo = false;
		FILETIME escritura;
		if (GetFileType(f) == FILE_TYPE_DISK && GetFileTime(f, nullptr, nullptr, &escritura)
			&& CompareFileTime(&escritura, &ultimaEscritura) != 0)
		{
			char bufer[TAMANO_MAXIMO_DEL_TEXTO + 1];
			DWORD leidos = 0;
			Ajuste ajuste;
			if (ReadFile(f, bufer, sizeof(bufer), &leidos, nullptr) && leerAjuste(std::string(bufer, leidos), ajuste))
			{
				ultimaEscritura = escritura;
				prepararEtapa(ajuste, muestreo, taller, salida);
				nuevo = true;
			}
		}
		CloseHandle(f);
		return nuevo;
	}

	static unsigned __stdcall vigilar(void* yo)
	{
		// Una excepción aquí tumbaría el motor de sonido: se queda sonando el último ajuste.
		try { static_cast<VigiaDelAjuste*>(yo)->vigilar(); } catch (...) {}
		return 0;
	}

	void vigilar()
	{
		HANDLE aviso = INVALID_HANDLE_VALUE;
		for (;;)
		{
			if (aviso == INVALID_HANDLE_VALUE)
				aviso = FindFirstChangeNotificationW(carpeta.c_str(), FALSE,
					FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_LAST_WRITE);

			if (leerSiCambio(etapaLeida))
			{
				AcquireSRWLockExclusive(&cerrojo);
				pendiente = etapaLeida;
				hayPendiente = true;
				ReleaseSRWLockExclusive(&cerrojo);
			}

			HANDLE esperas[2] = {fin, aviso};
			DWORD cual = WaitForMultipleObjects(aviso == INVALID_HANDLE_VALUE ? 1 : 2, esperas, FALSE, REPASO_MS);
			if (cual == WAIT_OBJECT_0 || cual == WAIT_FAILED) break;
			if (cual == WAIT_OBJECT_0 + 1 && !FindNextChangeNotification(aviso))
			{
				FindCloseChangeNotification(aviso);
				aviso = INVALID_HANDLE_VALUE;
			}
		}
		if (aviso != INVALID_HANDLE_VALUE) FindCloseChangeNotification(aviso);
	}

	std::wstring carpeta, comun, propio, ruta;
	double muestreo = 48000;
	HANDLE hilo = nullptr, fin = nullptr;
	FILETIME ultimaEscritura = {};
	SRWLOCK cerrojo = SRWLOCK_INIT;
	Etapa pendiente, etapaLeida;
	Taller taller; // solo lo usa quien lee: `arrancar` antes de crear el hilo y después el hilo
	bool hayPendiente = false;
};

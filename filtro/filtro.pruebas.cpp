// =======================================
// filtro — PRUEBAS: el dominio y la DLL real, SIN instalar nada ni tocar el sonido del PC
// =======================================
//
// Uso:  filtro.pruebas.exe <dll de pruebas> <carpeta del ajuste de esa dll>
//       filtro.pruebas.exe --wav <ajuste.txt> <entrada.wav de 16 bits> <salida.wav>
// La DLL se carga como lo haría Windows (fábrica COM, bloqueo de formato, bloques de 10 ms), pero
// dentro de este programa. Lo que NO prueba: que el motor de sonido real acepte cargarla.

#include <initguid.h>
#include "infraestructura/vigia-del-ajuste.h"
#include "dominio/ajustar.h"
#include <Unknwn.h>
#include <mmreg.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <chrono>
#include <cstdio>
#include <fstream>
#include <iterator>
#include <limits>
#include <vector>

DEFINE_GUID(CLSID_FILTRO, 0x5b0e6c0d, 0x7c39, 0x4b5e, 0x9c, 0x59, 0x6d, 0x3a, 0x30, 0xd1, 0xe2, 0xf7);

static int fallos = 0, hechas = 0;
static void comprobar(bool bien, const char* regla, double dato = 0)
{
	hechas++;
	if (!bien) fallos++;
	printf("%s %s", bien ? "  ok  " : "FALLO ", regla);
	if (dato != 0) printf("  [%.4g]", dato);
	printf("\n");
}

static const char* BOSE = "activo=1\ngraves=4.5\ncuerpo=2.5\nvoces=-2\ndetalle=6\nbrillo=-4\n";
static const char* APAGADO = "activo=0\ngraves=4.5\ncuerpo=2.5\nvoces=-2\ndetalle=6\nbrillo=-4\n";

static Taller taller;
static Ajuste ajusteDe(const std::string& texto) { Ajuste a; leerAjuste(texto, a); return a; }
static Etapa etapaDe(const Ajuste& a, double fs) { Etapa e; prepararEtapa(a, fs, taller, e); return e; }
static std::string nuevo(const char* bandas, int cuantas, const char* extra = "")
{
	return "activo=1\n" + std::string(extra) + "bandas=" + std::to_string(cuantas) + "\n" + bandas;
}

static std::vector<float> tono(double hz, double muestreo, unsigned tramas, double amplitud = 0.5)
{
	std::vector<float> v(tramas * 2);
	for (unsigned t = 0; t < tramas; t++) v[t * 2] = v[t * 2 + 1] = float(amplitud * sin(2 * PI * hz * t / muestreo));
	return v;
}
static double nivel(const std::vector<float>& v, size_t desde)
{
	double suma = 0;
	for (size_t i = desde; i < v.size(); i++) suma += double(v[i]) * v[i];
	return 10 * log10(suma / (v.size() - desde) + 1e-30);
}

static void probarAjuste()
{
	printf("\nAJUSTE\n");
	Ajuste a;
	comprobar(leerAjuste(BOSE, a) && a.activo && a.cuantas == 5 && a.bandas[0].db == 4.5 && a.bandas[4].forma == Forma::EstanteAgudo && a.bandas[4].db == -4, "lee el ajuste de la primera version");
	comprobar(leerAjuste("version=1\r\nperfil=Bose\r\nactivo=1\r\ngraves=1\r\ncuerpo=0\r\nvoces=0\r\ndetalle=0\r\nbrillo=0", a), "admite CRLF e ignora claves desconocidas");
	comprobar(!leerAjuste("activo=1\ngraves=4.5\ncuer", a), "rechaza un fichero a medio escribir");
	comprobar(!leerAjuste("", a) && !leerAjuste("activo=si\ngraves=1\ncuerpo=0\nvoces=0\ndetalle=0\nbrillo=0", a), "rechaza vacio y encendido ilegible");
	comprobar(!leerAjuste("activo=1\ngraves=nan\ncuerpo=0\nvoces=0\ndetalle=0\nbrillo=0", a), "rechaza NaN");
	comprobar(!leerAjuste("activo=1\ngraves=1e999\ncuerpo=0\nvoces=0\ndetalle=0\nbrillo=0", a), "rechaza infinito");
	comprobar(!leerAjuste("activo=1\ngraves=C:\\malo.dll\ncuerpo=0\nvoces=0\ndetalle=0\nbrillo=0", a), "rechaza una ruta como valor");
	comprobar(!leerAjuste(std::string(9000, 'a'), a), "rechaza un texto enorme");
	comprobar(leerAjuste("activo=1\ngraves=900\ncuerpo=-900\nvoces=0\ndetalle=0\nbrillo=0", a) && a.bandas[0].db == 12 && a.bandas[1].db == -12, "acota a +-12 dB el formato antiguo");
	comprobar(leerAjuste(nuevo("banda=campana;5000;2.4;6;12;1\nbanda=corte-grave;30;0.71;0;24;0\n", 2, "solo=1\natenuacion=-3\n"), a)
		&& a.cuantas == 2 && a.bandas[0].q == 2.4 && a.bandas[1].forma == Forma::CorteGrave && a.bandas[1].pendiente == 24
		&& !a.bandas[1].activa && a.solo == 1 && a.atenuacionDb == -3, "lee bandas libres");
	comprobar(leerAjuste(nuevo("", 0), a) && a.cuantas == 0, "admite un ajuste sin bandas");
	comprobar(!leerAjuste(nuevo("banda=campana;5000;2.4;6;12;1\n", 2), a), "rechaza si faltan bandas");
	comprobar(!leerAjuste(nuevo("banda=campana;5000;2.4;6;12\n", 1), a) && !leerAjuste(nuevo("banda=campana;5000;2.4;6;12;1;x\n", 1), a), "rechaza una banda a medias o con campos de mas");
	comprobar(!leerAjuste(nuevo("banda=C:\\malo.dll;5000;2.4;6;12;1\n", 1), a), "rechaza una forma desconocida");
	comprobar(leerAjuste(nuevo("banda=campana;9e9;900;900;900;1\n", 1, "atenuacion=50\n"), a) && a.bandas[0].hz == 20000 && a.bandas[0].q == 16
		&& a.bandas[0].db == 18 && a.bandas[0].pendiente == 48 && a.atenuacionDb == 0, "acota frecuencia, Q, ganancia y pendiente");
	{
		std::string muchas; for (int i = 0; i < 25; i++) muchas += "banda=campana;1000;1;1;12;1\n";
		comprobar(!leerAjuste(nuevo(muchas.c_str(), 25), a), "rechaza mas de 24 bandas");
	}
	{
		const char* capas = "firmas=2\nfirma=campana;300;1;4;12;1\nfirma=campana;5000;2;6;12;1\nsalas=1\nsala=campana;60;3;-8;12;1\n";
		std::string eq = nuevo("banda=campana;1000;1;3;12;1\n", 1, capas);
		comprobar(leerAjuste(eq, a) && a.cuantas == 1 && a.firma.cuantas == 2 && a.sala.cuantas == 1 && a.sala.bandas[0].db == -8, "lee la firma y la sala aparte de la ecualizacion");
		Curva c = calcularCurva(a, 48000, taller);
		double suma = 0; for (double f : {60.0, 300.0, 1000.0, 5000.0}) { double e = analogicoDb(a.bandas[0], f) + analogicoDb(a.sala.bandas[0], f) + analogicoDb(a.firma.bandas[0], f) + analogicoDb(a.firma.bandas[1], f); suma = fmax(suma, fabs(e - c.sinMargen(f))); }
		comprobar(suma < 0.05 && c.margenDb < -5.9, "las tres capas suenan sumadas y el margen las cuenta todas", c.margenDb);
		comprobar(!leerAjuste(nuevo("", 0, "firmas=2\nfirma=campana;300;1;4;12;1\n"), a) && !leerAjuste(nuevo("", 0, "firma=campana;300;1;4;12;1\n"), a), "rechaza una firma a medias");
		std::string muchas = "firmas=17\n"; for (int i = 0; i < 17; i++) muchas += "firma=campana;1000;1;1;12;1\n";
		comprobar(!leerAjuste(nuevo("", 0, muchas.c_str()), a), "rechaza mas de 16 bandas de firma");
	}
	srand(7);
	for (int n = 0; n < 200000; n++)
	{
		std::string s = n % 2 ? BOSE : nuevo("banda=campana;5000;2.4;6;12;1\nbanda=corte-agudo;9000;1;0;48;1\n", 2, "solo=0\n");
		for (int k = 0; k < 4; k++) s[rand() % s.size()] = char(rand());
		if (leerAjuste(s, a)) for (int k = 0; k < a.cuantas; k++) if (!(fabs(a.bandas[k].db) <= 18 && a.bandas[k].hz >= 20 && a.bandas[k].hz <= 20000 && a.bandas[k].q >= 0.2 && a.bandas[k].q <= 16 && a.solo < a.cuantas)) { comprobar(false, "texto danado da un valor fuera de rango"); return; }
	}
	comprobar(true, "200.000 textos danados: ninguno rompe ni se sale de rango");
}

static void probarAjustar()
{
	printf("\nFIRMAS: de una curva medida a bandas\n");
	std::vector<double> hz, db;
	for (int i = 0; i <= 120; i++) hz.push_back(20 * pow(1000, i / 120.0));
	Ajuste a = ajusteDe(BOSE);
	for (double f : hz) { double s = 0; for (int k = 0; k < 5; k++) s += analogicoDb(a.bandas[k], f); db.push_back(s); }
	auto peor = [&](const std::vector<Banda>& l) { double p = 0; for (size_t i = 0; i < hz.size(); i++) { double s = 0; for (const Banda& b : l) s += analogicoDb(b, hz[i]); if (hz[i] < 16000) p = fmax(p, fabs(s - db[i])); } return p; };
	auto t0 = std::chrono::steady_clock::now();
	std::vector<Banda> l = ajustarBandas(hz, db, 10);
	double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
	comprobar(peor(l) < 0.5, "reencuentra una curva hecha con bandas (peor dB)", peor(l));
	comprobar(ms < 500, "sin hacer esperar (ms)", ms);
	db.assign(hz.size(), 0); comprobar(ajustarBandas(hz, db, 10).empty(), "una curva plana no necesita bandas");
	for (size_t i = 0; i < hz.size(); i++) db[i] = i % 2 ? 40 : -40;
	bool sano = true; for (const Banda& b : ajustarBandas(hz, db, 10)) sano = sano && std::isfinite(b.db) && fabs(b.db) <= 12 && b.q <= 4 && b.hz >= 25 && b.hz <= 14000;
	comprobar(sano, "una medicion absurda no da bandas extremas");
}

static void probarDiseno()
{
	printf("\nDISENO: lo digital contra lo analogico ideal\n");
	for (double fs : {44100.0, 48000.0, 96000.0, 192000.0})
	{
		double peor = 0, peorZona = 0; Banda culpable; int disenos = 0;
		auto t0 = std::chrono::steady_clock::now();
		for (int forma = 0; forma < NUMERO_DE_FORMAS; forma++)
			for (double hz : {20.0, 150.0, 1000.0, 5000.0, 9000.0, 12000.0, 16000.0, 20000.0})
				for (double q : {0.3, 0.71, 2.0, 6.0, 12.0})
					for (double db : {-18.0, 6.0, 18.0})
					{
						bool corte = forma == 3 || forma == 4 || forma == 5;
						if (corte && db != 6) continue;
						Banda b; b.forma = Forma(forma); b.hz = hz; b.q = q; b.db = db; b.pendiente = q < 1 ? 12 : q < 5 ? 24 : 48;
						disenos++;
						auto secciones = taller.secciones(b, fs, false);
						double e = 0;
						for (double f = 10; f <= 20000; f *= 1.02)
						{
							double ideal = 1, real = 1;
							for (const Prototipo& p : prototiposDe(b)) ideal *= p.potencia(f);
							for (const Coeficientes& c : secciones) real *= potenciaEn(c, f, fs);
							if (ideal > 1e-4) e = fmax(e, fabs(enDecibelios(real) - enDecibelios(ideal)));
						}
						for (const Coeficientes& c : secciones) if (!(fabs(c.a2) < 1 && fabs(c.a1) < 1 + c.a2)) e = 1e9;
						if (forma == 5) { peorZona = fmax(peorZona, e); continue; }
						if (e > peor) { peor = e; culpable = b; }
					}
		double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count() / disenos;
		char t[160]; sprintf_s(t, "a %.0f Hz, hasta 20 kHz (peor: %s %.0f Hz Q %.2g %+.0f dB; %.2f ms por banda)", fs, NOMBRES_DE_FORMA[int(culpable.forma)], culpable.hz, culpable.q, culpable.db, ms);
		comprobar(peor <= 0.1, t, peor);
		comprobar(peorZona <= 0.3, "   y las muescas, mientras no bajan de -40 dB", peorZona);
	}
}

static void probarCadena()
{
	printf("\nCADENA\n");
	for (double fs : {44100.0, 48000.0, 96000.0, 192000.0})
	{
		Ajuste a = ajusteDe(BOSE);
		Curva curva = calcularCurva(a, fs, taller);
		double peor = 0;
		for (double hz : {40.0, 80.0, 290.0, 1000.0, 2000.0, 5000.0, 12000.0})
		{
			unsigned n = unsigned(fs);
			auto e = tono(hz, fs, n), s = e;
			Cadena c; c.empezar(fs, 2, etapaDe(a, fs));
			c.procesar(s.data(), e.data(), n);
			double medido = nivel(s, n) - nivel(e, n);
			peor = fmax(peor, fabs(medido - (curva.sinMargen(hz) + curva.margenDb)));
		}
		char t[96]; sprintf_s(t, "a %.0f Hz lo que suena coincide con la curva (error dB)", fs);
		comprobar(peor < 0.05, t, peor);
	}
	{
		auto e = tono(1000, 48000, 4800), s = e;
		Cadena c; c.empezar(48000, 2, etapaDe(ajusteDe(APAGADO), 48000));
		c.procesar(s.data(), s.data(), 4800);
		comprobar(memcmp(e.data(), s.data(), e.size() * 4) == 0, "apagado: identico bit a bit");
	}
	{
		double peor = -99;
		for (int n = 0; n < 400; n++)
		{
			Ajuste a; a.cuantas = 1 + rand() % 12; a.activo = true;
			for (int k = 0; k < a.cuantas; k++)
			{
				a.bandas[k].forma = Forma(rand() % NUMERO_DE_FORMAS); a.bandas[k].hz = 20 * pow(1000.0, rand() / double(RAND_MAX));
				a.bandas[k].q = 0.2 * pow(80.0, rand() / double(RAND_MAX)); a.bandas[k].db = (rand() % 361 - 180) / 10.0; a.bandas[k].pendiente = 6 * (1 + rand() % 8);
			}
			Curva c = calcularCurva(a, 44100, taller);
			for (double hz = 15; hz < 22000; hz *= 1.007) peor = fmax(peor, c.sinMargen(hz) + c.margenDb);
		}
		comprobar(peor < 0.1, "400 ajustes al azar de hasta 12 bandas: nada supera el original (dB)", peor);
	}
	{
		auto e = tono(60, 48000, 48000), s = e;
		Cadena c; c.empezar(48000, 2, etapaDe(ajusteDe(APAGADO), 48000));
		Etapa on = etapaDe(ajusteDe(BOSE), 48000), off = etapaDe(ajusteDe(APAGADO), 48000);
		for (int b = 0; b < 100; b++)
		{
			if (b % 10 == 5 && c.admiteCambio()) c.cambiar(b % 20 == 5 ? on : off);
			c.procesar(&s[b * 960], &e[b * 960], 480);
		}
		double saltoE = 0, saltoS = 0;
		for (size_t i = 2; i < e.size(); i++) { saltoE = fmax(saltoE, fabs(e[i] - e[i - 2])); saltoS = fmax(saltoS, fabs(s[i] - s[i - 2])); }
		comprobar(saltoS < saltoE * 1.5, "encender y apagar sin chasquidos (salto relativo)", saltoS / saltoE);
	}
	{
		// Arrastrar un punto: 60 cambios por segundo, con la frecuencia, la Q y el tipo moviendose.
		auto e = tono(200, 44100, 44100), s = e;
		auto paso = [&](int n) { char t[128]; sprintf_s(t, "banda=%s;%.1f;%.2f;%.1f;12;1\n", n / 20 % 2 ? "estante-agudo" : "campana", 200 * pow(60.0, n / 60.0), 0.5 + n / 10.0, 12 - n / 5.0); return ajusteDe(nuevo(t, 1)); };
		Cadena c; c.empezar(44100, 2, etapaDe(paso(0), 44100));
		for (int b = 0; b < 100; b++) { if (c.admiteCambio()) c.cambiar(etapaDe(paso(b * 60 / 100), 44100)); c.procesar(&s[b * 882], &e[b * 882], 441); }
		double saltoE = 0, saltoS = 0;
		for (size_t i = 2; i < e.size(); i++) { saltoE = fmax(saltoE, fabs(e[i] - e[i - 2])); saltoS = fmax(saltoS, fabs(s[i] - s[i - 2])); }
		comprobar(saltoS < saltoE * 1.5, "arrastrar un punto sin chasquidos (salto relativo)", saltoS / saltoE);
	}
	{
		auto medir = [&](const std::string& t, double hz) { auto e = tono(hz, 48000, 48000), s = e; Cadena c; c.empezar(48000, 2, etapaDe(ajusteDe(t), 48000)); c.procesar(s.data(), e.data(), 48000); return nivel(s, 48000) - nivel(e, 48000); };
		Ajuste a0; const char* dos = "banda=campana;1000;2;0;12;1\nbanda=campana;5000;2;0;12;1\n";
		comprobar(fabs(medir(nuevo(dos, 2, "solo=0\n"), 1000)) < 0.1 && medir(nuevo(dos, 2, "solo=0\n"), 8000) < -20, "solo: se oye su zona y se apaga el resto");
		comprobar(fabs(medir(nuevo(dos, 2, "atenuacion=-6\n"), 1000) + 6) < 0.01, "la atenuacion baja todo");
		comprobar(fabs(medir(nuevo(dos, 2, "volumen=5\n"), 1000) - 5) < 0.01 && fabs(medir(nuevo(dos, 2, "volumen=99\n"), 1000) - 15) < 0.01 && fabs(medir(nuevo(dos, 2, "volumen=-9\n"), 1000)) < 0.01, "el volumen sube lo pedido, de 0 a 15 dB");
		comprobar(!leerAjuste(nuevo(dos, 2, "volumen=mucho\n"), a0), "un volumen ilegible se rechaza");
		std::string mudo = nuevo(dos, 2, "volumen=5\n"); mudo[7] = '0';
		comprobar(fabs(medir(mudo, 1000)) < 0.001, "apagado no sube nada");
		std::string apagado = nuevo(dos, 2, "atenuacion=-6\n"); apagado[7] = '0';
		comprobar(fabs(medir(apagado, 3000) + 6) < 0.01, "la atenuacion tambien actua apagado (para comparar)");
		Curva sube = calcularCurva(ajusteDe(nuevo("banda=estante-grave;80;0.7;6;12;1\n", 1)), 48000, taller);
		comprobar(sube.sonoridadDb < -5 && sube.sonoridadDb > -6, "subir solo graves apenas cambia la sonoridad (dB con margen)", sube.sonoridadDb);
	}
	{
		std::string muchas; for (int i = 0; i < 24; i++) { char t[96]; sprintf_s(t, "banda=campana;%.0f;4;%d;12;1\n", 30 * pow(600.0, i / 23.0), i % 2 ? 5 : -5); muchas += t; }
		std::vector<float> v(441 * 2, 0.1f);
		Cadena c; c.empezar(44100, 2, etapaDe(ajusteDe(nuevo(muchas.c_str(), 24)), 44100));
		auto t0 = std::chrono::steady_clock::now();
		for (int b = 0; b < 3000; b++) c.procesar(v.data(), v.data(), 441);
		double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
		comprobar(ms < 1500, "consumo con 24 bandas: % de un nucleo", ms / 30000 * 100);
	}
	{
		auto e = tono(1000, 48000, 9600), s = e;
		e[100] = std::numeric_limits<float>::quiet_NaN();
		Cadena c; c.empezar(48000, 2, etapaDe(ajusteDe(BOSE), 48000));
		for (int b = 0; b < 20; b++) c.procesar(&s[b * 960], &e[b * 960], 480);
		bool sano = true; for (size_t i = 9600; i < s.size(); i++) sano = sano && std::isfinite(s[i]);
		comprobar(sano, "una muestra corrupta no deja el filtro mudo");
	}
	{
		std::vector<float> v(480 * 2, 0.1f);
		Cadena c; c.empezar(48000, 2, etapaDe(ajusteDe(BOSE), 48000));
		auto t0 = std::chrono::steady_clock::now();
		for (int b = 0; b < 6000; b++) c.procesar(v.data(), v.data(), 480);
		double ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
		comprobar(ms < 1200, "consumo: % de un nucleo a 48 kHz", ms / 60000 * 100);
	}
}

static void escribir(const std::wstring& ruta, const char* texto)
{
	std::wstring temporal = ruta + L".nuevo";
	{ std::ofstream f(temporal, std::ios::binary); f << texto; }
	MoveFileExW(temporal.c_str(), ruta.c_str(), MOVEFILE_REPLACE_EXISTING);
}

// La ficha de la salida, como la da Windows: solo contesta a su identificador.
struct FichaDeSalida : IPropertyStore
{
	const wchar_t* id;
	explicit FichaDeSalida(const wchar_t* id) : id(id) {}
	HRESULT __stdcall QueryInterface(const IID&, void** s) override { *s = nullptr; return E_NOINTERFACE; }
	ULONG __stdcall AddRef() override { return 2; }
	ULONG __stdcall Release() override { return 1; }
	HRESULT __stdcall GetCount(DWORD* n) override { *n = 1; return S_OK; }
	HRESULT __stdcall GetAt(DWORD, PROPERTYKEY*) override { return E_NOTIMPL; }
	HRESULT __stdcall GetValue(const PROPERTYKEY& k, PROPVARIANT* v) override
	{
		PropVariantInit(v);
		if (k.pid != 4 || k.fmtid.Data1 != 0x1da5d803) return S_OK;
		size_t largo = (wcslen(id) + 1) * sizeof(wchar_t);
		v->vt = VT_LPWSTR; v->pwszVal = (wchar_t*)CoTaskMemAlloc(largo); memcpy(v->pwszVal, id, largo);
		return S_OK;
	}
	HRESULT __stdcall SetValue(const PROPERTYKEY&, const PROPVARIANT&) override { return E_NOTIMPL; }
	HRESULT __stdcall Commit() override { return S_OK; }
};

static void probarDll(const wchar_t* dll, const std::wstring& carpeta)
{
	printf("\nDLL COMO LA USARIA WINDOWS\n");
	CoInitializeEx(nullptr, COINIT_MULTITHREADED);
	std::wstring fichero = carpeta + L"\\ajuste.txt";
	escribir(fichero, BOSE);
	HMODULE m = LoadLibraryW(dll);
	comprobar(m != nullptr, "la DLL carga");
	if (!m) { printf("error %lu\n", GetLastError()); return; }
	typedef HRESULT(__stdcall* Obtener)(const CLSID&, const IID&, void**);
	typedef HRESULT(__stdcall* Descargable)();
	Obtener obtener = (Obtener)GetProcAddress(m, "DllGetClassObject");
	Descargable descargable = (Descargable)GetProcAddress(m, "DllCanUnloadNow");
	IClassFactory* fabrica = nullptr; IAudioProcessingObject* apo = nullptr;
	IAudioProcessingObjectRT* rt = nullptr; IAudioProcessingObjectConfiguration* cfg = nullptr; IAudioSystemEffects* fx = nullptr;
	comprobar(SUCCEEDED(obtener(CLSID_FILTRO, IID_PPV_ARGS(&fabrica))), "da su fabrica");
	comprobar(SUCCEEDED(fabrica->CreateInstance(nullptr, IID_PPV_ARGS(&apo))), "crea el filtro");
	comprobar(SUCCEEDED(apo->QueryInterface(IID_PPV_ARGS(&rt))) && SUCCEEDED(apo->QueryInterface(IID_PPV_ARGS(&cfg)))
		&& SUCCEEDED(apo->QueryInterface(IID_PPV_ARGS(&fx))), "ofrece las interfaces que pide Windows");
	APOInitSystemEffects inicio = {}; inicio.APOInit.cbSize = sizeof(inicio); inicio.APOInit.clsid = CLSID_FILTRO;
	comprobar(SUCCEEDED(apo->Initialize(sizeof(inicio), (BYTE*)&inicio)), "se inicializa");

	UNCOMPRESSEDAUDIOFORMAT f = {KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, 2, 4, 32, 48000, 3};
	IAudioMediaType *tipo = nullptr, *propuesto = nullptr;
	CreateAudioMediaTypeFromUncompressedAudioFormat(&f, &tipo);
	comprobar(apo->IsInputFormatSupported(tipo, tipo, &propuesto) == S_OK, "acepta 48 kHz estereo en coma flotante");
	if (propuesto) propuesto->Release();

	std::vector<float> bufer(480 * 2);
	APO_CONNECTION_DESCRIPTOR d = {APO_CONNECTION_BUFFER_TYPE_EXTERNAL, (UINT_PTR)bufer.data(), 480, tipo, APO_CONNECTION_DESCRIPTOR_SIGNATURE};
	APO_CONNECTION_DESCRIPTOR* pd = &d;
	HRESULT hr = cfg->LockForProcess(1, &pd, 1, &pd);
	comprobar(SUCCEEDED(hr), "queda listo para procesar");
	if (FAILED(hr)) { printf("hr %08lx\n", hr); return; }

	size_t fase = 0;
	auto pasar = [&](unsigned bloques, double hz, UINT32 bandera = BUFFER_VALID, bool tiempoReal = false) {
		double sumaE = 0, sumaS = 0; APO_BUFFER_FLAGS ultima = BUFFER_INVALID;
		for (unsigned b = 0; b < bloques; b++)
		{
			for (unsigned t = 0; t < 480; t++, fase++) bufer[t * 2] = bufer[t * 2 + 1] = float(0.5 * sin(2 * PI * hz * fase / 48000));
			if (b >= bloques / 2) for (float x : bufer) sumaE += double(x) * x;
			APO_CONNECTION_PROPERTY e = {(UINT_PTR)bufer.data(), 480, (APO_BUFFER_FLAGS)bandera, APO_CONNECTION_PROPERTY_SIGNATURE}, s = e, *pe = &e, *ps = &s;
			rt->APOProcess(1, &pe, 1, &ps);
			ultima = s.u32BufferFlags;
			if (b >= bloques / 2) for (float x : bufer) sumaS += double(x) * x;
			if (tiempoReal) Sleep(1);
		}
		if (bandera == BUFFER_SILENT) return ultima == BUFFER_SILENT && sumaS == 0 ? 0.0 : 999.0;
		return 10 * log10(sumaS / sumaE);
	};
	auto esperado = [&](const char* texto, double hz) { Curva c = calcularCurva(ajusteDe(texto), 48000, taller); return c.sinMargen(hz) + c.margenDb; };

	double g = pasar(100, 5000);
	comprobar(fabs(g - esperado(BOSE, 5000)) < 0.05, "aplica el perfil desde el primer sonido (dB a 5 kHz)", g);
	comprobar(pasar(4, 1000, BUFFER_SILENT) == 0, "el silencio sale como silencio");
	escribir(fichero, APAGADO); Sleep(150); pasar(20, 1000);
	comprobar(fabs(pasar(20, 1000)) < 1e-6, "apagar en el fichero apaga el filtro sonando");
	const char* graves = "activo=1\ngraves=12\ncuerpo=0\nvoces=0\ndetalle=0\nbrillo=0\n";
	escribir(fichero, graves); Sleep(150); pasar(20, 1000); g = pasar(60, 1000);
	comprobar(fabs(g - esperado(graves, 1000)) < 0.05, "un cambio se oye en marcha (dB a 1 kHz)", g);
	escribir(fichero, "activo=1\ngraves=basura"); Sleep(150); pasar(20, 1000);
	comprobar(fabs(pasar(60, 1000) - g) < 1e-3, "un fichero danado conserva el ajuste anterior");
	DeleteFileW(fichero.c_str()); Sleep(150); pasar(20, 1000);
	comprobar(fabs(pasar(60, 1000) - g) < 1e-3, "si desaparece el fichero, sigue sonando igual");
	for (int i = 0; i < 100; i++) { escribir(fichero, i % 2 ? BOSE : graves); pasar(1, 1000, BUFFER_VALID, true); }
	escribir(fichero, BOSE); Sleep(200); pasar(20, 1000);
	comprobar(fabs(pasar(60, 1000) - esperado(BOSE, 1000)) < 0.05, "100 cambios seguidos: acaba en el ultimo");

	bool ciclos = true;
	for (int i = 0; i < 50; i++) { ciclos = ciclos && SUCCEEDED(cfg->UnlockForProcess()); ciclos = ciclos && SUCCEEDED(cfg->LockForProcess(1, &pd, 1, &pd)); }
	comprobar(ciclos, "50 paradas y arranques seguidos");
	cfg->UnlockForProcess();

	// Cada salida con su ajuste.
	const wchar_t* ID = L"{636cb3ee-bbdc-4574-a3d9-2b75a0b829a3}";
	std::wstring propio = carpeta + L"\\ajuste-" + ID + L".txt";
	auto en = [&](const wchar_t* id) {
		FichaDeSalida ficha(id); inicio.pAPOEndpointProperties = &ficha;
		bool bien = SUCCEEDED(apo->Initialize(sizeof(inicio), (BYTE*)&inicio)) && SUCCEEDED(cfg->LockForProcess(1, &pd, 1, &pd));
		double db = bien ? pasar(100, 5000) : 999;
		return db;
	};
	escribir(fichero, BOSE); DeleteFileW(propio.c_str());
	comprobar(fabs(en(ID) - esperado(BOSE, 5000)) < 0.05, "una salida sin ajuste propio usa el comun"); cfg->UnlockForProcess();
	escribir(propio, graves);
	comprobar(fabs(en(ID) - esperado(graves, 5000)) < 0.05, "una salida con ajuste propio usa el suyo");
	escribir(fichero, APAGADO); Sleep(150); pasar(20, 5000);
	comprobar(fabs(pasar(60, 5000) - esperado(graves, 5000)) < 0.05, "y no se entera de los cambios en el de los auriculares");
	escribir(propio, BOSE); Sleep(150); pasar(20, 5000);
	comprobar(fabs(pasar(60, 5000) - esperado(BOSE, 5000)) < 0.05, "pero si de los suyos"); cfg->UnlockForProcess();
	escribir(fichero, graves);
	comprobar(fabs(en(L"{65fe76a7-e470-4912-a2c4-dde0d8ac5309}") - esperado(graves, 5000)) < 0.05, "otra salida sigue con el comun"); cfg->UnlockForProcess();
	comprobar(fabs(en(L"..\\..\\cualquier-sitio") - esperado(graves, 5000)) < 0.05, "un identificador raro se ignora"); cfg->UnlockForProcess();
	DeleteFileW(propio.c_str()); escribir(fichero, BOSE);
	tipo->Release(); fx->Release(); cfg->Release(); rt->Release(); apo->Release(); fabrica->Release();
	comprobar(descargable() == S_OK, "no deja objetos vivos al cerrar");
	FreeLibrary(m);
}

static int pasarWav(const wchar_t* ajuste, const wchar_t* entrada, const wchar_t* salida)
{
	std::ifstream fa(ajuste, std::ios::binary), fe(entrada, std::ios::binary);
	std::string texto((std::istreambuf_iterator<char>(fa)), {}), w((std::istreambuf_iterator<char>(fe)), {});
	Ajuste a;
	if (!leerAjuste(texto, a)) { printf("ajuste ilegible\n"); return 1; }
	if (w.size() < 44 || w.compare(0, 4, "RIFF") || w.compare(8, 4, "WAVE")) { printf("no es un WAV\n"); return 1; }
	unsigned canales = 0, muestreo = 0, bits = 0;
	for (size_t p = 12; p + 8 <= w.size();)
	{
		unsigned n; memcpy(&n, &w[p + 4], 4);
		if (n > w.size() - p - 8) n = unsigned(w.size() - p - 8);
		if (!w.compare(p, 4, "fmt ") && n >= 16) { canales = (unsigned char)w[p + 10]; memcpy(&muestreo, &w[p + 12], 4); bits = (unsigned char)w[p + 22]; }
		if (!w.compare(p, 4, "data"))
		{
			if (bits != 16 || !canales || !muestreo) { printf("solo WAV de 16 bits\n"); return 1; }
			size_t total = n / 2 / canales * canales;
			std::vector<short> s(total); memcpy(s.data(), &w[p + 8], total * 2);
			std::vector<float> v(total);
			for (size_t i = 0; i < total; i++) v[i] = s[i] / 32768.f;
			Cadena c; c.empezar(muestreo, canales, etapaDe(a, muestreo));
			c.procesar(v.data(), v.data(), unsigned(total / canales));
			size_t recortes = 0;
			for (size_t i = 0; i < total; i++) { float x = roundf(v[i] * 32768.f); if (x > 32767 || x < -32768) recortes++; s[i] = short(fmaxf(-32768, fminf(32767, x))); }
			memcpy(&w[p + 8], s.data(), total * 2);
			std::ofstream(salida, std::ios::binary) << w;
			printf("%zu muestras, %u Hz, %u canales, %zu saturadas\n", total, muestreo, canales, recortes);
			return 0;
		}
		p += 8 + size_t(n) + (n & 1);
	}
	printf("WAV sin datos\n"); return 1;
}

// Mide en vivo lo que haría el filtro mientras otro programa cambia el ajuste: "dB a 1 kHz;dB a 5 kHz".
static int escuchar(const wchar_t* carpeta, int segundos)
{
	VigiaDelAjuste vigia(carpeta, L"ajuste.txt");
	Etapa inicial; vigia.arrancar(48000, inicial);
	Cadena c; c.empezar(48000, 2, inicial);
	auto uno = tono(1000, 48000, 4800), cinco = tono(5000, 48000, 4800), s = uno;
	for (int v = 0; v < segundos * 10; v++, Sleep(100))
	{
		Etapa e;
		if (c.admiteCambio() && vigia.recoger(e)) c.cambiar(e);
		c.procesar(s.data(), uno.data(), 4800); c.procesar(s.data(), uno.data(), 4800);
		double a = nivel(s, 0) - nivel(uno, 0);
		c.procesar(s.data(), cinco.data(), 4800); c.procesar(s.data(), cinco.data(), 4800);
		printf("%.3f;%.3f\n", a, nivel(s, 0) - nivel(cinco, 0)); fflush(stdout);
	}
	return 0;
}

int wmain(int n, wchar_t** arg)
{
	if (n == 5 && !wcscmp(arg[1], L"--wav")) return pasarWav(arg[2], arg[3], arg[4]);
	if (n == 4 && !wcscmp(arg[1], L"--escuchar")) return escuchar(arg[2], _wtoi(arg[3]));
	if (n != 3) { printf("faltan la dll y la carpeta\n"); return 2; }
	probarAjuste(); probarAjustar(); probarDiseno(); probarCadena(); probarDll(arg[1], arg[2]);
	printf("\n%d comprobaciones, %d fallos\n", hechas, fallos);
	return fallos ? 1 : 0;
}

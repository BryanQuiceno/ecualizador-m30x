// =======================================
// filtro / dominio — EL AJUSTE: tres capas de bandas y un encendido (puro)
// =======================================
//
// INVARIANTE: un ajuste solo contiene números acotados y formas de una lista cerrada. El texto lo
// puede escribir cualquier programa del usuario y lo lee el motor de sonido de Windows, así que
// aquí NO puede entrar nunca una ruta, un nombre de fichero ni nada que se cargue o ejecute.
// Esa es la diferencia de seguridad con Equalizer APO: no añadir claves de ese tipo.
//
// Un texto incompleto o con un valor ilegible se rechaza ENTERO (se sigue con el ajuste
// anterior): así un fichero a medio escribir no produce un sonido raro.
//
// Texto:  activo=1 / atenuacion=0 / volumen=0 (opcional) / solo=-1 / bandas=2 / banda=forma;hz;q;db;pendiente;activa (x2)
// Las otras dos capas son opcionales y se escriben igual:
//   firmas=N / firma=...  el carácter de un auricular    ·   salas=N / sala=...  la corrección de la habitación
// Suenan las tres sumadas; `solo` solo mira las bandas de la ecualización.
// También se lee el formato antiguo de cinco ganancias (graves=, cuerpo=...), para no perder ajustes.

#pragma once
#include <cmath>
#include <cstdlib>
#include <string>

const int BANDAS_MAXIMAS = 24, BANDAS_DE_APOYO = 16;
const double GANANCIA_MAXIMA_DB = 18, HZ_MINIMO = 20, HZ_MAXIMO = 20000, Q_MINIMO = 0.2, Q_MAXIMO = 16, ATENUACION_MAXIMA_DB = 40, VOLUMEN_MAXIMO_DB = 15;
const size_t TAMANO_MAXIMO_DEL_TEXTO = 8192;

enum class Forma { Campana, EstanteGrave, EstanteAgudo, CorteGrave, CorteAgudo, Muesca, Inclinacion };
const int NUMERO_DE_FORMAS = 7;
const char* const NOMBRES_DE_FORMA[NUMERO_DE_FORMAS] = {
	"campana", "estante-grave", "estante-agudo", "corte-grave", "corte-agudo", "muesca", "inclinacion"};

struct Banda
{
	Forma forma = Forma::Campana;
	double hz = 1000, q = 1, db = 0;
	int pendiente = 12; // dB por octava; solo cuenta en los cortes
	bool activa = true;
};

struct Apoyo { int cuantas = 0; Banda bandas[BANDAS_DE_APOYO]; };

struct Ajuste
{
	bool activo = false;
	double atenuacionDb = 0; // baja todo, también apagado: para comparar a igual volumen
	double volumenDb = 0;    // sube lo que el margen bajó; solo encendido. Lo elige el usuario y puede saturar
	int solo = -1;           // si apunta a una banda, solo se oye su zona
	int cuantas = 0;
	Banda bandas[BANDAS_MAXIMAS];
	Apoyo firma, sala;
};

inline double acotar(double v, double minimo, double maximo) { return v < minimo ? minimo : v > maximo ? maximo : v; }

inline bool leerNumero(const std::string& texto, double& salida)
{
	char* resto = nullptr;
	salida = std::strtod(texto.c_str(), &resto);
	return !texto.empty() && *resto == '\0' && std::isfinite(salida);
}

inline bool leerBanda(const std::string& texto, Banda& banda)
{
	std::string partes[6];
	size_t inicio = 0;
	for (int i = 0; i < 6; i++)
	{
		size_t fin = texto.find(';', inicio);
		if ((fin == std::string::npos) != (i == 5)) return false;
		partes[i] = texto.substr(inicio, i == 5 ? std::string::npos : fin - inicio);
		inicio = fin + 1;
	}
	int forma = 0;
	while (forma < NUMERO_DE_FORMAS && partes[0] != NOMBRES_DE_FORMA[forma]) forma++;
	double hz, q, db, pendiente;
	if (forma == NUMERO_DE_FORMAS || !leerNumero(partes[1], hz) || !leerNumero(partes[2], q) || !leerNumero(partes[3], db)
		|| !leerNumero(partes[4], pendiente) || (partes[5] != "0" && partes[5] != "1")) return false;
	banda.forma = Forma(forma);
	banda.hz = acotar(hz, HZ_MINIMO, HZ_MAXIMO);
	banda.q = acotar(q, Q_MINIMO, Q_MAXIMO);
	banda.db = acotar(db, -GANANCIA_MAXIMA_DB, GANANCIA_MAXIMA_DB);
	banda.pendiente = 6 * int(acotar(pendiente, 6, 48) / 6 + 0.5);
	banda.activa = partes[5] == "1";
	return true;
}

// Las cinco bandas fijas de la primera versión.
struct BandaAntigua { const char* clave; Forma forma; double hz, q; };
const BandaAntigua BANDAS_ANTIGUAS[5] = {
	{"graves", Forma::EstanteGrave, 80, 0.7}, {"cuerpo", Forma::Campana, 290, 1.6}, {"voces", Forma::Campana, 2000, 1.4},
	{"detalle", Forma::Campana, 5000, 2.4}, {"brillo", Forma::EstanteAgudo, 9000, 0.7}};

// Devuelve false (sin tocar `salida`) si el texto no es un ajuste completo y legible.
inline bool leerAjuste(const std::string& texto, Ajuste& salida)
{
	if (texto.size() > TAMANO_MAXIMO_DEL_TEXTO || texto.find('\0') != std::string::npos) return false;

	Ajuste leido;
	bool hayActivo = false, hayAntigua[5] = {};
	double anunciadas = -1, anunciadasFirma = 0, anunciadasSala = 0, solo = -1, numero;
	Banda antiguas[5];
	for (size_t inicio = 0; inicio < texto.size();)
	{
		size_t fin = texto.find('\n', inicio);
		if (fin == std::string::npos) fin = texto.size();
		std::string linea = texto.substr(inicio, fin - inicio);
		inicio = fin + 1;
		if (!linea.empty() && linea.back() == '\r') linea.pop_back();
		size_t igual = linea.find('=');
		if (igual == std::string::npos) continue;
		std::string clave = linea.substr(0, igual), valor = linea.substr(igual + 1);

		if (clave == "activo")
		{
			if (valor != "0" && valor != "1") return false;
			leido.activo = valor == "1";
			hayActivo = true;
		}
		else if (clave == "atenuacion")
		{
			if (!leerNumero(valor, numero)) return false;
			leido.atenuacionDb = acotar(numero, -ATENUACION_MAXIMA_DB, 0);
		}
		else if (clave == "volumen")
		{
			if (!leerNumero(valor, numero)) return false;
			leido.volumenDb = acotar(numero, 0, VOLUMEN_MAXIMO_DB);
		}
		else if (clave == "solo") { if (!leerNumero(valor, solo)) return false; }
		else if (clave == "bandas") { if (!leerNumero(valor, anunciadas)) return false; }
		else if (clave == "banda")
		{
			if (leido.cuantas == BANDAS_MAXIMAS || !leerBanda(valor, leido.bandas[leido.cuantas])) return false;
			leido.cuantas++;
		}
		else if (clave == "firmas") { if (!leerNumero(valor, anunciadasFirma)) return false; }
		else if (clave == "salas") { if (!leerNumero(valor, anunciadasSala)) return false; }
		else if (clave == "firma" || clave == "sala")
		{
			Apoyo& capa = clave == "firma" ? leido.firma : leido.sala;
			if (capa.cuantas == BANDAS_DE_APOYO || !leerBanda(valor, capa.bandas[capa.cuantas])) return false;
			capa.cuantas++;
		}
		else for (int i = 0; i < 5; i++)
		{
			if (clave != BANDAS_ANTIGUAS[i].clave) continue;
			if (!leerNumero(valor, numero)) return false;
			antiguas[i].forma = BANDAS_ANTIGUAS[i].forma;
			antiguas[i].hz = BANDAS_ANTIGUAS[i].hz;
			antiguas[i].q = BANDAS_ANTIGUAS[i].q;
			antiguas[i].db = acotar(numero, -12, 12);
			hayAntigua[i] = true;
		}
	}
	if (!hayActivo || anunciadasFirma != leido.firma.cuantas || anunciadasSala != leido.sala.cuantas) return false;
	if (anunciadas < 0)
	{
		if (leido.cuantas) return false;
		for (bool hay : hayAntigua) if (!hay) return false;
		for (int i = 0; i < 5; i++) leido.bandas[i] = antiguas[i];
		leido.cuantas = 5;
	}
	else if (anunciadas != leido.cuantas) return false;
	if (solo >= 0 && solo < leido.cuantas) leido.solo = int(solo);
	salida = leido;
	return true;
}

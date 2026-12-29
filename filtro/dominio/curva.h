/*
	Partió de Equalizer APO 1.4.2 (filters/BiQuad.h y BiQuad.cpp), Copyright (C) 2013 Jonas Thedering.
	Reescrito el 28/12/2026 por Bryan Quiceno. GNU GPL versión 2 o posterior, SIN NINGUNA GARANTÍA. Ver LICENSE.
*/
// =======================================
// filtro / dominio — LA CURVA: del ajuste a secciones, decibelios, margen y sonoridad (puro)
// =======================================
//
// INVARIANTE: el margen (`margenDb`) baja el volumen justo lo que sube el punto más alto de la
// curva, así que ecualizar nunca amplifica una frecuencia por encima del original. Sin él, subir
// graves saturaría. La ventana dibuja la curva con ESTAS mismas funciones (a través de la DLL):
// no copiarlas en C#, o el dibujo y el sonido acabarían contando cosas distintas.

#pragma once
#include "diseno.h"
#include <deque>

inline std::vector<Prototipo> prototiposDe(const Banda& b)
{
	double A = std::pow(10.0, b.db / 40), r = std::sqrt(A) / b.q, k = 1 / b.q;
	switch (b.forma)
	{
	case Forma::Campana: return {{b.hz, {1, A / b.q, 1}, {1, 1 / (A * b.q), 1}}};
	case Forma::EstanteGrave: return {{b.hz, {A * A, A * r, A}, {1, r, A}}};
	case Forma::EstanteAgudo: return {{b.hz, {A, A * r, A * A}, {A, r, 1}}};
	case Forma::Muesca: return {{b.hz, {1, 0, 1}, {1, k, 1}}};
	case Forma::Inclinacion: { double g = std::pow(10.0, b.db / 20); return {{b.hz, {1, g, 0}, {g, 1, 0}}}; }
	default: break;
	}
	// Cortes: Butterworth del orden pedido. La Q (0,71 = sin realce) se aplica a la sección más resonante.
	bool graves = b.forma == Forma::CorteGrave;
	int orden = b.pendiente / 6;
	std::vector<Prototipo> lista;
	for (int i = 0; i < orden / 2; i++)
	{
		double q = 1 / (2 * std::cos(PI * (orden % 2 ? i + 1.0 : i + 0.5) / orden));
		if (i == orden / 2 - 1) q *= b.q / std::sqrt(0.5);
		lista.push_back(graves ? Prototipo{b.hz, {0, 0, 1}, {1, 1 / q, 1}} : Prototipo{b.hz, {1, 0, 0}, {1, 1 / q, 1}});
	}
	if (orden % 2) lista.push_back(graves ? Prototipo{b.hz, {0, 1, 0}, {1, 1, 0}} : Prototipo{b.hz, {1, 0, 0}, {1, 1, 0}});
	return lista;
}

// Lo que se oye al dejar sola una banda: su zona, no su ganancia.
inline std::vector<Prototipo> zonaDe(const Banda& b)
{
	if (b.forma == Forma::EstanteGrave || b.forma == Forma::CorteGrave) return {{b.hz, {1, 0, 0}, {1, std::sqrt(2.0), 1}}};
	if (b.forma == Forma::EstanteAgudo || b.forma == Forma::CorteAgudo) return {{b.hz, {0, 0, 1}, {1, std::sqrt(2.0), 1}}};
	double k = 1 / std::fmax(b.q, 0.7);
	return {{b.hz, {0, k, 0}, {1, k, 1}}};
}

// Diseñar una banda cuesta cerca de un milisegundo; se recuerdan las últimas para que arrastrar sea fluido.
class Taller
{
public:
	const std::vector<Coeficientes>& secciones(const Banda& b, double muestreo, bool soloZona)
	{
		for (Hecha& h : hechas)
			if (h.zona == soloZona && h.muestreo == muestreo && h.banda.forma == b.forma && h.banda.hz == b.hz && h.banda.q == b.q
				&& h.banda.db == b.db && h.banda.pendiente == b.pendiente) return h.secciones;
		Hecha nueva{b, muestreo, soloZona, {}};
		bool neutra = !soloZona && b.db == 0 && b.forma != Forma::CorteGrave && b.forma != Forma::CorteAgudo && b.forma != Forma::Muesca;
		if (!neutra && b.hz < muestreo * 0.47)
			for (const Prototipo& p : soloZona ? zonaDe(b) : prototiposDe(b))
				for (const Coeficientes& c : digitalizar(p, muestreo)) nueva.secciones.push_back(c);
		if (hechas.size() >= 128) hechas.pop_front();
		hechas.push_back(nueva);
		return hechas.back().secciones;
	}
private:
	struct Hecha { Banda banda; double muestreo; bool zona; std::vector<Coeficientes> secciones; };
	std::deque<Hecha> hechas;
};

struct Curva
{
	double muestreo = 48000, margenDb = 0;
	double sonoridadDb = 0; // cuánto más fuerte suena, con el margen puesto, música de espectro rosa (BS.1770)
	std::vector<Coeficientes> secciones;

	double sinMargen(double hz) const
	{
		double p = 1;
		for (const Coeficientes& c : secciones) p *= potenciaEn(c, hz, muestreo);
		return enDecibelios(p);
	}
};

// Ponderación K de ITU-R BS.1770 (sus coeficientes son para 48 kHz).
inline double ponderacionK(double hz)
{
	const Coeficientes cabeza{1.53512485958697, -2.69169618940638, 1.19839281085285, -1.69065929318241, 0.73248077421585};
	const Coeficientes graves{1, -2, 1, -1.99004745483398, 0.99007225036621};
	return potenciaEn(cabeza, hz, 48000) * potenciaEn(graves, hz, 48000);
}

inline Curva calcularCurva(const Ajuste& ajuste, double muestreo, Taller& taller)
{
	const int PUNTOS = 400;
	Curva curva;
	curva.muestreo = muestreo;
	std::vector<const Banda*> bandas;
	for (int i = 0; i < ajuste.sala.cuantas; i++) bandas.push_back(&ajuste.sala.bandas[i]);
	for (int i = 0; i < ajuste.firma.cuantas; i++) bandas.push_back(&ajuste.firma.bandas[i]);
	for (int i = 0; i < ajuste.cuantas; i++) bandas.push_back(&ajuste.bandas[i]);
	for (const Banda* b : bandas)
		if (b->activa)
			for (const Coeficientes& c : taller.secciones(*b, muestreo, false)) curva.secciones.push_back(c);

	double antes = 0, despues = 0, techo = muestreo * 0.499;
	std::vector<std::pair<double, double>> puntos; // Hz y dB
	auto mirar = [&](double hz) { double db = curva.sinMargen(hz); puntos.push_back({hz, db}); return db; };
	for (int i = 0; i <= PUNTOS; i++)
	{
		double hz = 10 * std::pow(techo / 10, double(i) / PUNTOS), db = mirar(hz);
		if (hz > 20000) continue;
		double k = ponderacionK(hz);
		antes += k; despues += k * std::pow(10.0, db / 10);
	}
	// Los picos estrechos caen entre dos puntos: se mira también cerca de cada banda y se afina cada cima.
	for (const Banda* b : bandas)
		for (int j = -12; j <= 12; j++)
			mirar(std::fmin(b->hz * std::pow(2.0, j / (24 * b->q)), techo));
	std::sort(puntos.begin(), puntos.end());
	double maximo = 0;
	for (auto& p : puntos) maximo = std::fmax(maximo, p.second);
	const double visto = maximo;
	for (size_t i = 1; i + 1 < puntos.size(); i++)
	{
		if (puntos[i].second < visto - 3 || puntos[i].second < puntos[i - 1].second || puntos[i].second < puntos[i + 1].second) continue;
		double a = puntos[i - 1].first, b = puntos[i + 1].first;
		for (int paso = 0; paso < 24; paso++)
		{
			double c = a + (b - a) * 0.4, d = a + (b - a) * 0.6;
			if (curva.sinMargen(c) > curva.sinMargen(d)) b = d; else a = c;
		}
		maximo = std::fmax(maximo, curva.sinMargen((a + b) / 2));
	}
	curva.margenDb = -maximo;
	curva.sonoridadDb = 10 * std::log10(despues / antes) + curva.margenDb;
	return curva;
}

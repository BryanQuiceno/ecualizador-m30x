// =======================================
// filtro / dominio — AJUSTAR: de una curva medida a unas pocas bandas que la imitan (puro)
// =======================================
//
// Lo usa la ventana para convertir la medición de un auricular en una firma. No corre en el hilo de audio.
// Dos estantes en los extremos y campanas donde más falta, afinadas todas a la vez por mínimos cuadrados
// amortiguados (Levenberg-Marquardt). Usa los mismos prototipos que el sonido, así que no hay segunda fórmula.
// INVARIANTES: ganancias de ±12 dB y campanas anchas (Q <= 4): los picos estrechos de una medición son de esa
// unidad y de esa oreja artificial, y copiarlos sonaría peor. Por encima de 10 kHz la medición pesa menos.

#pragma once
#include "curva.h"

const double GANANCIA_DE_FIRMA_DB = 12;

inline double analogicoDb(const Banda& b, double hz)
{
	double p = 1;
	for (const Prototipo& x : prototiposDe(b)) p *= x.potencia(hz);
	return enDecibelios(p);
}

inline std::vector<Banda> ajustarBandas(const std::vector<double>& hz, const std::vector<double>& db, int maximas)
{
	const size_t n = hz.size();
	std::vector<Banda> bandas;
	auto peso = [&](size_t i) { return hz[i] > 10000 ? 0.4 : hz[i] < 30 ? 0.6 : 1.0; };
	auto falta = [&](const std::vector<Banda>& lista) {
		std::vector<double> r(n);
		for (size_t i = 0; i < n; i++) { r[i] = db[i]; for (const Banda& b : lista) r[i] -= analogicoDb(b, hz[i]); r[i] *= peso(i); }
		return r;
	};
	auto coste = [](const std::vector<double>& r) { double s = 0; for (double v : r) s += v * v; return s; };
	auto mover = [](Banda b, int cual, double paso) {
		bool campana = b.forma == Forma::Campana;
		if (cual == 0) b.hz = acotar(b.hz * std::pow(2, paso), b.forma == Forma::EstanteAgudo ? 4000 : 25, b.forma == Forma::EstanteGrave ? 300 : 14000);
		if (cual == 1) b.db = acotar(b.db + paso * 6, -GANANCIA_DE_FIRMA_DB, GANANCIA_DE_FIRMA_DB);
		if (cual == 2) b.q = acotar(b.q * std::pow(2, paso), 0.4, campana ? 4 : 0.9);
		return b;
	};
	auto afinar = [&](int vueltas) {
		std::vector<double> r = falta(bandas);
		double actual = coste(r), freno = 0.1;
		const size_t m = bandas.size() * 3;
		for (int v = 0; v < vueltas && freno < 1e6; v++)
		{
			// Las filas de más son el freno: sujetan cada parámetro cerca de donde estaba.
			std::vector<std::vector<double>> j(m, std::vector<double>(n + m, 0));
			for (size_t k = 0; k < m; k++)
			{
				const Banda &b = bandas[k / 3], mas = mover(b, k % 3, 0.01), menos = mover(b, k % 3, -0.01);
				for (size_t i = 0; i < n; i++) j[k][i] = (analogicoDb(mas, hz[i]) - analogicoDb(menos, hz[i])) / 0.02 * peso(i);
				j[k][n + k] = std::sqrt(freno) * 3;
			}
			std::vector<double> y = r, paso(m);
			y.resize(n + m, 0);
			if (!diseno::resolver(j, y, paso)) break;
			std::vector<Banda> prueba = bandas;
			for (size_t k = 0; k < m; k++) prueba[k / 3] = mover(prueba[k / 3], k % 3, acotar(paso[k], -0.5, 0.5));
			std::vector<double> rp = falta(prueba);
			double nuevo = coste(rp);
			if (nuevo < actual)
			{
				bool quieto = actual - nuevo < actual * 1e-4;
				bandas = prueba; r = rp; actual = nuevo; freno = std::fmax(freno / 3, 1e-4);
				if (quieto) break;
			}
			else freno *= 4;
		}
	};
	auto bastante = [&] { return std::sqrt(coste(falta(bandas)) / n) < 0.15; };
	if (n < 8 || maximas < 1 || bastante()) return bandas;

	for (Forma forma : {Forma::EstanteGrave, Forma::EstanteAgudo})
	{
		if (int(bandas.size()) == maximas) break;
		Banda b; b.forma = forma; b.hz = forma == Forma::EstanteGrave ? 90 : 9000; b.q = 0.7; b.db = 0;
		bandas.push_back(b);
	}
	afinar(12);
	while (int(bandas.size()) < maximas && !bastante())
	{
		// La campana siguiente va donde falta más durante media octava, no en el pico más fino.
		std::vector<double> r = falta(bandas);
		size_t mejor = 0; double mayor = 0;
		for (size_t i = 0; i < n; i++)
		{
			if (hz[i] < 25 || hz[i] > 14000) continue;
			double s = 0; int c = 0;
			for (size_t k = 0; k < n; k++) if (std::fabs(std::log2(hz[k] / hz[i])) < 0.25) { s += r[k]; c++; }
			if (std::fabs(s / c) > std::fabs(mayor)) { mayor = s / c; mejor = i; }
		}
		if (mayor == 0) break;
		Banda b; b.hz = hz[mejor]; b.q = 1.4; b.db = acotar(mayor, -GANANCIA_DE_FIRMA_DB, GANANCIA_DE_FIRMA_DB);
		bandas.push_back(b);
		afinar(12);
	}
	afinar(40);
	std::vector<Banda> utiles;
	for (const Banda& b : bandas) if (std::fabs(b.db) >= 0.1) utiles.push_back(b);
	return utiles;
}

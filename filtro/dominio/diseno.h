// =======================================
// filtro / dominio — EL DISEÑO: de una forma analógica ideal a secciones digitales (puro)
// =======================================
//
// PROBLEMA: la receta habitual (bilineal) aplasta los agudos: a 44,1 kHz una campana en 12 kHz se
// desvía casi 2 dB de lo que se dibuja. Aquí se busca el filtro digital cuyo |H|² se ajusta al
// analógico hasta 20,5 kHz (idea de M. Vicanek, «Matched Second Order Digital Filters», ampliada a
// grado 4 con mínimos cuadrados). |H|² es un cociente de polinomios en x = sen²(pi·f/fs).
//
// INVARIANTES:
//  - Toda sección que sale de aquí es estable (polos dentro del círculo): lo que no, se descarta.
//  - Fase mínima y sin retraso añadido.
//  - Se elige el candidato más sencillo con error < 0,01 dB; si no hay, el de menor error. La receta
//    bilineal es siempre candidata, así que nunca se queda sin filtro.
// Medido (filtro.pruebas): dentro de 0,1 dB hasta 20 kHz en campanas, estantes y cortes.

#pragma once
#include "ajuste.h"
#include <algorithm>
#include <complex>
#include <vector>

const double PI = 3.14159265358979323846;

struct Coeficientes { double b0 = 1, b1 = 0, b2 = 0, a1 = 0, a2 = 0; };

inline double potenciaEn(const Coeficientes& c, double hz, double muestreo)
{
	// En función de sen²(w/2) para no perder precisión en graves.
	double s = std::sin(PI * hz / muestreo), x = s * s;
	double n = (c.b0 + c.b1 + c.b2) * (c.b0 + c.b1 + c.b2) - 4 * (c.b0 * c.b1 + 4 * c.b0 * c.b2 + c.b1 * c.b2) * x + 16 * c.b0 * c.b2 * x * x;
	double d = (1 + c.a1 + c.a2) * (1 + c.a1 + c.a2) - 4 * (c.a1 + 4 * c.a2 + c.a1 * c.a2) * x + 16 * c.a2 * x * x;
	return std::fmax(n, 0) / std::fmax(d, 1e-300);
}
inline double enDecibelios(double potencia) { return 10 * std::log10(std::fmax(potencia, 1e-15)); }

// H(s) = (n0 + n1·s + n2·s²) / (d0 + d1·s + d2·s²), con s normalizada a `hz`.
struct Prototipo
{
	double hz, n[3], d[3];
	double potencia(double f) const
	{
		double w = f / hz, w2 = w * w;
		double nr = n[0] - n[2] * w2, ni = n[1] * w, dr = d[0] - d[2] * w2, di = d[1] * w;
		return (nr * nr + ni * ni) / (dr * dr + di * di);
	}
};

namespace diseno
{
	typedef std::complex<double> Complejo;
	typedef std::vector<double> Polinomio; // del término independiente al de mayor grado

	inline double evaluar(const Polinomio& p, double x) { double v = 0; for (size_t i = p.size(); i--;) v = v * x + p[i]; return v; }

	// Mínimos cuadrados por Householder. `m` por columnas; devuelve false si es singular.
	inline bool resolver(std::vector<std::vector<double>>& m, std::vector<double>& y, std::vector<double>& s)
	{
		size_t filas = y.size(), n = m.size();
		std::vector<double> diagonal(n);
		for (size_t k = 0; k < n; k++)
		{
			double norma = 0;
			for (size_t i = k; i < filas; i++) norma += m[k][i] * m[k][i];
			norma = std::sqrt(norma);
			if (!(norma > 1e-13)) return false;
			if (m[k][k] > 0) norma = -norma;
			diagonal[k] = norma;
			m[k][k] -= norma;
			double h = -norma * m[k][k];
			auto reflejar = [&](std::vector<double>& c) {
				double p = 0;
				for (size_t i = k; i < filas; i++) p += m[k][i] * c[i];
				p /= h;
				for (size_t i = k; i < filas; i++) c[i] -= p * m[k][i];
			};
			for (size_t j = k + 1; j < n; j++) reflejar(m[j]);
			reflejar(y);
		}
		s.assign(n, 0);
		for (size_t k = n; k--;)
		{
			double v = y[k];
			for (size_t j = k + 1; j < n; j++) v -= m[j][k] * s[j];
			s[k] = v / diagonal[k];
			if (!std::isfinite(s[k])) return false;
		}
		return true;
	}

	// Raíces por Laguerre con deflación; las complejas salen por parejas conjugadas (solo se guarda una).
	inline bool raices(Polinomio p, std::vector<Complejo>& salida)
	{
		double suma = 0;
		for (double c : p) suma += std::fabs(c);
		while (p.size() > 1 && std::fabs(p.back()) <= 1e-14 * suma) p.pop_back();
		const Polinomio original = p;
		auto buscar = [](const Polinomio& q, Complejo z) {
			double n = double(q.size() - 1);
			for (int i = 0; i < 80; i++)
			{
				Complejo v = q.back(), d = 0, dd = 0;
				for (size_t k = q.size() - 1; k--;) { dd = dd * z + d; d = d * z + v; v = v * z + q[k]; }
				if (std::abs(v) == 0) break;
				Complejo g = d / v, h = g * g - 2.0 * dd / v, r = std::sqrt((n - 1) * (n * h - g * g));
				Complejo e = std::abs(g + r) > std::abs(g - r) ? g + r : g - r;
				Complejo paso = std::abs(e) > 0 ? n / e : Complejo(1 + std::abs(z), 0.3);
				z -= paso;
				if (std::abs(paso) < 1e-15 * std::abs(z)) break;
			}
			return z;
		};
		while (p.size() > 1)
		{
			Complejo z = buscar(original, buscar(p, 0));
			if (!std::isfinite(z.real()) || !std::isfinite(z.imag())) return false;
			if (p.size() == 2 || std::fabs(z.imag()) < 1e-9 * std::abs(z)) z = z.real();
			salida.push_back(z);
			Polinomio q(p.size() - (z.imag() == 0 ? 1 : 2));
			if (z.imag() == 0)
			{
				double r = p.back();
				for (size_t k = p.size() - 1; k--;) { q[k] = r; r = p[k] + r * z.real(); }
			}
			else
			{
				double s = 2 * z.real(), t = -std::norm(z), r1 = 0, r2 = 0;
				for (size_t k = p.size(); k-- > 2;) { double r = p[k] + s * r1 + t * r2; q[k - 2] = r; r2 = r1; r1 = r; }
			}
			p = q;
		}
		return true;
	}

	// De cada raíz en x a su pareja dentro del círculo unidad, agrupadas en polinomios 1 + c1·z⁻¹ + c2·z⁻².
	inline std::vector<std::pair<double, double>> enSecciones(const std::vector<Complejo>& raicesX)
	{
		std::vector<std::pair<double, double>> pares;
		std::vector<double> reales;
		for (Complejo r : raicesX)
		{
			Complejo raiz = 2.0 * std::sqrt(r * (r - 1.0)), z = 1.0 - 2.0 * r + raiz;
			if (std::abs(z) > 1) z = 1.0 - 2.0 * r - raiz;
			if (r.imag() == 0) reales.push_back(z.real()); else pares.push_back({-2 * z.real(), std::norm(z)});
		}
		std::sort(reales.begin(), reales.end());
		for (size_t i = 0; i < reales.size(); i += 2)
			if (i + 1 < reales.size()) pares.push_back({-(reales[i] + reales[i + 1]), reales[i] * reales[i + 1]});
			else pares.push_back({-reales[i], 0});
		return pares;
	}

	inline std::vector<Coeficientes> bilineal(const Prototipo& p, double muestreo)
	{
		double k = 1 / std::tan(PI * p.hz / muestreo), kk = k * k;
		double a0 = p.d[0] + p.d[1] * k + p.d[2] * kk;
		Coeficientes c;
		c.b0 = (p.n[0] + p.n[1] * k + p.n[2] * kk) / a0; c.b1 = 2 * (p.n[0] - p.n[2] * kk) / a0; c.b2 = (p.n[0] - p.n[1] * k + p.n[2] * kk) / a0;
		c.a1 = 2 * (p.d[0] - p.d[2] * kk) / a0; c.a2 = (p.d[0] - p.d[1] * k + p.d[2] * kk) / a0;
		return {c};
	}

	inline bool ajustar(const Prototipo& p, double muestreo, int grado, const std::vector<double>& hz, std::vector<Coeficientes>& salida)
	{
		// Ceros que se conocen de antemano y se imponen exactos: en 0 Hz (cortes de graves) o en `hz` (muesca).
		bool muesca = p.n[1] == 0 && p.n[0] != 0 && p.n[2] != 0;
		int enCero = p.n[0] != 0 ? 0 : p.n[1] != 0 ? 1 : 2, conocidos = muesca ? 2 : enCero;
		double x0 = std::pow(std::sin(PI * p.hz / muestreo), 2);
		std::vector<double> x, objetivo, peso;
		for (double f : hz)
		{
			double v = std::pow(std::sin(PI * f / muestreo), 2), k = muesca ? (v - x0) * (v - x0) : std::pow(v, enCero);
			if (k < 1e-13 * (muesca ? x0 * x0 : 0) || (conocidos && k == 0)) continue;
			x.push_back(v); objetivo.push_back(p.potencia(f) / k); peso.push_back(1);
		}
		int nb = grado - conocidos + 1, n = nb + grado;
		Polinomio num, den;
		for (int vuelta = 0; vuelta < 10; vuelta++)
		{
			std::vector<std::vector<double>> m(n, std::vector<double>(x.size()));
			std::vector<double> y(x.size()), escala(n), s;
			for (size_t i = 0; i < x.size(); i++)
			{
				double w = 1 / (peso[i] * std::fmax(objetivo[i], 1e-12)), v = w;
				for (int j = 0; j < nb; j++, v *= x[i]) m[j][i] = v;
				v = -w * objetivo[i] * x[i];
				for (int j = nb; j < n; j++, v *= x[i]) m[j][i] = v;
				y[i] = w * objetivo[i];
			}
			for (int j = 0; j < n; j++)
			{
				for (double v : m[j]) escala[j] = std::fmax(escala[j], std::fabs(v));
				if (!(escala[j] > 0)) return false;
				for (double& v : m[j]) v /= escala[j];
			}
			if (!resolver(m, y, s)) return false;
			num.assign(nb, 0); den.assign(grado + 1, 1);
			for (int j = 0; j < nb; j++) num[j] = s[j] / escala[j];
			for (int j = nb; j < n; j++) den[j - nb + 1] = s[j] / escala[j];
			double cambio = 0;
			for (size_t i = 0; i < x.size(); i++)
			{
				double d = std::fabs(evaluar(den, x[i])) + 1e-12;
				cambio = std::fmax(cambio, std::fabs(d / peso[i] - 1));
				peso[i] = d;
			}
			if (cambio < 1e-7) break;
		}
		std::vector<Complejo> ceros, polos;
		if (!raices(num, ceros) || !raices(den, polos)) return false;
		auto arriba = enSecciones(ceros), abajo = enSecciones(polos);
		if (muesca) arriba.push_back({-2 * std::cos(2 * PI * p.hz / muestreo), 1});
		else if (enCero == 2) arriba.push_back({-2, 1});
		else if (enCero == 1)
		{
			auto suelta = std::find_if(arriba.begin(), arriba.end(), [](const std::pair<double, double>& c) { return c.second == 0; });
			if (suelta == arriba.end()) arriba.push_back({-1, 0});
			else { double r = -suelta->first; *suelta = {-(1 + r), r}; }
		}
		auto porAngulo = [](const std::pair<double, double>& a, const std::pair<double, double>& b) { return a.first < b.first; };
		std::sort(arriba.begin(), arriba.end(), porAngulo);
		std::sort(abajo.begin(), abajo.end(), porAngulo);
		salida.assign(std::max(arriba.size(), abajo.size()), Coeficientes());
		for (size_t i = 0; i < arriba.size(); i++) { salida[i].b1 = arriba[i].first; salida[i].b2 = arriba[i].second; }
		for (size_t i = 0; i < abajo.size(); i++) { salida[i].a1 = abajo[i].first; salida[i].a2 = abajo[i].second; }
		// Nivel: se iguala donde el original suena más fuerte.
		double mejor = 0, donde = hz[0];
		for (double f : hz) if (p.potencia(f) > mejor) { mejor = p.potencia(f); donde = f; }
		double tengo = 1;
		for (const Coeficientes& c : salida) tengo *= potenciaEn(c, donde, muestreo);
		double g = std::sqrt(mejor / tengo);
		if (!std::isfinite(g)) return false;
		salida[0].b0 *= g; salida[0].b1 *= g; salida[0].b2 *= g;
		return true;
	}

	inline double error(const Prototipo& p, double muestreo, const std::vector<double>& hz, const std::vector<Coeficientes>& secciones)
	{
		double peor = 0;
		for (const Coeficientes& c : secciones)
		{
			for (double v : {c.b0, c.b1, c.b2, c.a1, c.a2}) if (!std::isfinite(v)) return 1e9;
			if (!(std::fabs(c.a2) < 1 && std::fabs(c.a1) < 1 + c.a2)) return 1e9; // inestable
		}
		for (double f : hz)
		{
			double ideal = p.potencia(f), real = 1;
			if (ideal < 1e-5 || f > 20000) continue; // por debajo de -50 dB no se oye la diferencia
			for (const Coeficientes& c : secciones) real *= potenciaEn(c, f, muestreo);
			peor = std::fmax(peor, std::fabs(enDecibelios(real) - enDecibelios(ideal)));
		}
		// Por encima de 20 kHz no se exige parecido, pero sí que no aparezca un pico.
		double techo = 1;
		for (double f : hz) techo = std::fmax(techo, p.potencia(f));
		for (double f = hz.back(); f < muestreo / 2; f += muestreo / 400)
		{
			double real = 1;
			for (const Coeficientes& c : secciones) real *= potenciaEn(c, f, muestreo);
			if (real > 2 * std::fmax(techo, p.potencia(f))) return 1e6;
		}
		return peor;
	}
}

inline std::vector<Coeficientes> digitalizar(const Prototipo& p, double muestreo)
{
	const double ERROR_INAUDIBLE_DB = 0.01;
	std::vector<Coeficientes> mejor, prueba;
	double errorMejor = 1e12;
	// Segunda oportunidad para bandas pegadas a 20 kHz: ajustar también lo que hay por encima.
	for (double techo : {std::fmin(20500, muestreo * 0.47), muestreo * 0.495})
	{
		std::vector<double> hz;
		for (int i = 0; i < 110; i++) hz.push_back(5 * std::pow(techo / 5, i / 109.0));
		for (int i = -20; i <= 20; i++) { double f = p.hz * std::pow(2.0, i / 16.0); if (f < techo) hz.push_back(f); }
		std::sort(hz.begin(), hz.end());
		for (int grado = 1; grado <= 4; grado++)
		{
			if (grado == 1) prueba = diseno::bilineal(p, muestreo);
			else if (!diseno::ajustar(p, muestreo, grado, hz, prueba)) continue;
			double e = diseno::error(p, muestreo, hz, prueba);
			if (e < errorMejor) { errorMejor = e; mejor = prueba; }
			if (errorMejor < ERROR_INAUDIBLE_DB) return mejor;
		}
		if (errorMejor < 0.1) break;
	}
	return mejor;
}

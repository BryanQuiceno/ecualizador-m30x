# Genera los perfiles de Equalizer APO para los ATH-M30x y comprueba el resultado.
# Uso: python generar-perfiles.py [carpeta con m30x.csv y bose_*.csv de AutoEq/results]
#   Sin carpeta: solo escribe los .txt. Con carpeta: compara además con las curvas medidas del Bose QC Ultra.
# Cada filtro: (tipo, Hz, dB, Q). Tipos: PK campana, LSC estante grave, HSC estante agudo.
import cmath, csv, math, os, sys

FS = 48000
AQUI = os.path.dirname(os.path.abspath(__file__))
# Corrección de los M30x, común a los tres: hueco de 300 Hz, pico de 2 kHz, caída de 5 kHz, exceso de 10 kHz.
PERFILES = {
    'bose-qc-ultra': [('LSC', 80, 4.5, .7), ('PK', 290, 2.5, 1.6), ('PK', 2000, -2.0, 1.4),
                      ('PK', 5000, 6.0, 2.4), ('HSC', 9000, -4.0, .7)],
    'hifi-crystal':  [('LSC', 60, 2.0, .7), ('PK', 290, 2.0, 1.6), ('PK', 2000, -2.0, 1.4),
                      ('PK', 5000, 7.0, 2.4), ('HSC', 9000, -2.0, .7)],
    'bose-bass':     [('LSC', 85, 7.5, .7), ('PK', 290, 1.5, 1.6), ('PK', 2000, -1.5, 1.4),
                      ('PK', 5000, 6.0, 2.4), ('HSC', 9000, -4.0, .7)],
}

def filtro_db(t, fc, g, q, f):
    A = 10 ** (g / 40); w = 2 * math.pi * fc / FS; c = math.cos(w); al = math.sin(w) / (2 * q)
    if t == 'PK':
        b, a = (1 + al * A, -2 * c, 1 - al * A), (1 + al / A, -2 * c, 1 - al / A)
    else:
        s = 1 if t == 'LSC' else -1; r = 2 * math.sqrt(A) * al
        b = (A * ((A + 1) - s * (A - 1) * c + r), s * 2 * A * ((A - 1) - s * (A + 1) * c), A * ((A + 1) - s * (A - 1) * c - r))
        a = ((A + 1) + s * (A - 1) * c + r, -s * 2 * ((A - 1) + s * (A + 1) * c), (A + 1) + s * (A - 1) * c - r)
    z = cmath.exp(-2j * math.pi * f / FS)
    return 20 * math.log10(abs((b[0] + b[1] * z + b[2] * z * z) / (a[0] + a[1] * z + a[2] * z * z)))

def total(fs, f): return sum(filtro_db(*x, f) for x in fs)

def main():
    rejilla = [20 * 1000 ** (i / 600) for i in range(601)]
    for n, fs in PERFILES.items():
        pre = -math.ceil((max(total(fs, f) for f in rejilla) + .3) * 10) / 10
        with open(os.path.join(AQUI, n + '.txt'), 'w', encoding='utf-8', newline='\n') as o:
            o.write(f'# {n} - ATH-M30x en Focusrite (generado por generar-perfiles.py)\nDevice: Focusrite USB Audio\nPreamp: {pre} dB\n')
            for i, (t, fc, g, q) in enumerate(fs, 1):
                o.write(f'Filter {i}: ON {t} Fc {fc} Hz Gain {g} dB Q {q:.2f}\n')
        print(n, 'preamp', pre)
    if len(sys.argv) < 2: return
    def carga(x):
        r = [(float(l['frequency']), float(l['error'])) for l in csv.DictReader(open(os.path.join(sys.argv[1], x + '.csv'), encoding='utf8'))]
        m = lambda f: (lambda v: sum(v) / len(v))([e for h, e in r if f / 2 ** (1/6) <= h <= f * 2 ** (1/6)])
        base = sum(map(m, (300, 500, 700, 1000, 1500))) / 5
        return lambda f: m(f) - base
    m30 = carga('m30x'); bose = [carga(x) for x in ('bose_rtings', 'bose_filk', 'bose_kuulo', 'bose_hype')]
    print('   Hz  M30x  Bose(mediana)  distancia antes -> con cada perfil'); ant, desp = [], []
    for f in (30, 40, 60, 100, 150, 200, 300, 400, 600, 1000, 1500, 2000, 2400, 3000, 4000, 5000, 6000, 8000, 10000):
        v = sorted(b(f) for b in bose); med = (v[1] + v[2]) / 2; d = m30(f) - med
        c = [d + total(fs, f) for fs in PERFILES.values()]; ant.append(abs(d)); desp.append(abs(c[0]))
        print(f'{f:5} {m30(f):5.1f} {med:6.1f}   {d:6.1f} -> ' + ' '.join(f'{x:6.1f}' for x in c))
    print(f'distancia media a Bose: antes {sum(ant)/len(ant):.1f} dB, con bose-qc-ultra {sum(desp)/len(desp):.1f} dB')
main()

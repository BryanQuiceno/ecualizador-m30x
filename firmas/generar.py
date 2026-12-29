# =======================================
# firmas — ESCRIBE los .csv de esta carpeta a partir de unas pocas bandas
# =======================================
# Uso: python firmas/generar.py
# Cada firma son tres o cuatro bandas anchas con números redondos, elegidas a mano. No contienen mediciones de nadie.
# Para añadir una: ponerla aquí, ejecutar esto y apuntarla en README.md.
import math, pathlib

FIRMAS = {  # tipo (G estante grave, C campana, A estante agudo), Hz, dB, Q
    'Estantería clásica': [('C', 125, 2.5, 1.2), ('C', 400, -1.0, 1.0), ('C', 1100, 1.5, 1.5), ('A', 5000, 3.0, 0.7)],
    'Salón claro':        [('G', 40, -3.0, 0.7), ('C', 500, -0.5, 0.7), ('A', 4000, 3.0, 0.6)],
    'Portátil cálido':    [('C', 300, 1.0, 0.8), ('A', 11000, 2.5, 0.7)],
    'Portátil compacto':  [('G', 140, -1.5, 0.7), ('C', 8000, 1.5, 0.8)],
}

def db(tipo, f0, g, q, f):  # formas analógicas del Audio EQ Cookbook
    a = 10 ** (g / 40); s = 1j * f / f0; r = math.sqrt(a) / q
    if tipo == 'C': h = (s*s + s*a/q + 1) / (s*s + s/(a*q) + 1)
    elif tipo == 'G': h = a * (s*s + r*s + a) / (a*s*s + r*s + 1)
    else: h = a * (a*s*s + r*s + 1) / (s*s + r*s + a)
    return 20 * math.log10(abs(h))

for nombre, bandas in FIRMAS.items():
    filas = ['%.2f,%.2f\n' % (hz, sum(db(*b, hz) for b in bandas)) for hz in (20 * 1000 ** (i / 120) for i in range(121))]
    (pathlib.Path(__file__).parent / (nombre + '.csv')).write_text('frequency,error\n' + ''.join(filas), encoding='utf-8', newline='\n')

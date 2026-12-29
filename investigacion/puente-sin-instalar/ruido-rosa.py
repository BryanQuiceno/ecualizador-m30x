"""Ruido rosa por la salida virtual, comparado por tercios de octava. Uso: ruido-rosa.py <pasar.exe> <carpeta temporal>"""
import sys, subprocess, numpy as np
import os
exe, tmp = map(os.path.abspath, sys.argv[1:3])
def rosa(n, hz, semilla):
    f = np.fft.rfftfreq(n, 1/hz); e = np.random.default_rng(semilla).normal(size=(2, len(f), 2)) @ [1, 1j]
    e *= np.where((f >= 15) & (f < hz*.499), 1/np.sqrt(np.maximum(f, 1)), 0); x = np.fft.irfft(e, n).T
    return (x * 10**(-20/20) / np.sqrt((x**2).mean())).astype('f4')          # -20 dBFS RMS
CENTROS = 1000*2.0**(np.arange(-17, 14)/3)
for hz, sal in ((48000, 48000), (44100, 48000)):
    x = rosa(hz*12, hz, hz); x.tofile(f'{tmp}/e.f32')
    print(subprocess.run([exe, str(hz), f'{tmp}/e.f32', f'{tmp}/s.f32'], capture_output=True, text=True).stdout.strip())
    y = np.fromfile(f'{tmp}/s.f32', 'f4').reshape(-1, 2)[:, 0].astype(float)
    # Referencia: la entrada llevada a la frecuencia de salida por FFT (conversión ideal) y alineada con lo recogido.
    # Comparar espectros sin alinear daba +-2 dB falsos en graves: eran trozos de ruido distintos.
    X = np.fft.rfft(x[:, 0].astype(float)); n = len(x)*sal//hz; Z = np.zeros(n//2+1, complex); Z[:min(len(X), len(Z))] = X[:len(Z)]
    ref = np.fft.irfft(Z, n)*sal/hz; N = 2**int(np.ceil(np.log2(len(y)+n)))
    corr = np.fft.irfft(np.fft.rfft(y, N)*np.conj(np.fft.rfft(ref, N)), N); d = int(np.argmax(corr[:len(y)]))
    m = min(n, len(y)-d); a, b = ref[sal:m-sal], y[d+sal:d+m-sal]; L = len(a); f = np.fft.rfftfreq(L, 1/sal)
    A, B = np.fft.rfft(a*np.hanning(L)), np.fft.rfft(b*np.hanning(L)); W = B*np.conj(A)
    resto = (f > 200) & (f < 15000)
    q = 2**21; c = np.fft.irfft(np.fft.rfft(b, 2*q)*np.conj(np.fft.rfft(a, 2*q)), 2*q); y0, y1, y2 = c[-1], c[0], c[1]
    t = 0.5*(y0-y2)/(y0-2*y1+y2)                                             # retraso de menos de una muestra
    for _ in range(3):                                                        # se afina con la fase
        r = W*np.exp(2j*np.pi*f*t/sal); fr = f[resto]; g = np.angle((r[resto]*1).reshape(-1)); w = np.abs(r[resto])
        t -= np.sum(w*g*fr)/np.sum(w*fr*fr)*sal/(2*np.pi)
    B *= np.exp(2j*np.pi*f*t/sal); dif = []
    for k in CENTROS:
        z = (f >= k*2**(-1/6)) & (f < min(k*2**(1/6), 20000)); dif.append(20*np.log10(np.abs((B[z]*np.conj(A[z])).sum()/(np.abs(A[z])**2).sum())))
    z = (f > 20) & (f < 20000); e = np.sum(np.abs(B[z]-A[z])**2)/np.sum(np.abs(A[z])**2)
    print('  dif. por tercios (dB): ' + ' '.join(f'{k:.0f}:{v:+.3f}' for k, v in zip(CENTROS, dif)))
    print(f'  maxima {np.abs(dif).max():.4f} dB; error total 20 Hz-20 kHz: {10*np.log10(e+1e-30):.1f} dB respecto a la musica')
    print('  error por zonas (dB): ' + '  '.join(f'{lo}-{hi}: {10*np.log10(np.sum(np.abs(B[u]-A[u])**2)/np.sum(np.abs(A[u])**2)+1e-30):.1f}'
          for lo, hi in ((20, 1000), (1000, 5000), (5000, 10000), (10000, 16000), (16000, 19000), (19000, 20000)) for u in [(f >= lo) & (f < hi)]))

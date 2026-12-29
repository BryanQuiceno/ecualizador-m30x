"""Mide el sonido real de la Focusrite con el filtro encendido y apagado, con ruido rosa muy bajo (suena unos 15 s).
Uso, desde la raíz: python investigacion/respuesta-en-windows.py <pasar.exe>. Usa siete bandas de prueba y las compara con la curva analógica ideal; después deja el ajuste como estaba.
No sirve con música sonando: mirar que la coherencia sea 1."""
import numpy as np,subprocess,os,sys,time
os.makedirs('.tmp/puente',exist_ok=True)
hz=44100;n=hz*6;f=np.fft.rfftfreq(n,1/hz);r=np.random.default_rng(3)
e=(r.normal(size=len(f))+1j*r.normal(size=len(f)))*np.where((f>15)&(f<21500),1/np.sqrt(np.maximum(f,1)),0);x=np.fft.irfft(e,n);x*=10**(-45/20)/x.std()
np.repeat(x[:,None],2,1).astype('f4').tofile('.tmp/puente/fe.f32')
A='C:/ProgramData/Ecualizador M30x/ajuste.txt';orig=open(A,'rb').read()
hz=44100;x=np.fromfile('.tmp/puente/fe.f32','f4').reshape(-1,2)[:,0].astype(float);n=len(x);W=8192;w=np.hanning(W);g=np.fft.rfftfreq(W,1/hz)
Q=(40,80,150,290,500,1000,2000,3000,5000,7000,9000,12000,16000,18000,19500)
def medir(nom):
    subprocess.run([os.path.abspath(sys.argv[1]),'44100','.tmp/puente/fe.f32',f'.tmp/puente/{nom}.f32','Focusrite'],capture_output=True)
    y=np.fromfile(f'.tmp/puente/{nom}.f32','f4').reshape(-1,2)[:,0].astype(float);N=2**20
    c=np.fft.irfft(np.fft.rfft(y,N)*np.conj(np.fft.rfft(x,N)),N);d=int(abs(c[:len(y)]).argmax());m=min(n,len(y)-d)
    X=np.array([np.fft.rfft(x[i:i+W]*w) for i in range(hz//2,m-W,W//2)]);Y=np.array([np.fft.rfft(y[d+i:d+i+W]*w) for i in range(hz//2,m-W,W//2)])
    H=(Y*X.conj()).sum(0)/(abs(X)**2).sum(0);coh=abs((Y*X.conj()).sum(0))**2/((abs(X)**2).sum(0)*(abs(Y)**2).sum(0))
    print(nom,'coherencia',round(float(coh[(g>30)&(g<16000)].mean()),4),'latido',d);return H
PRUEBA=[('g',80,.7,4.5),('p',290,1.6,2.5),('p',2000,1.4,-2),('p',5000,2.4,6),('a',9000,.7,-4),('p',12000,2,6),('p',16000,4,-5)]
NOMBRE={'g':'estante-grave','p':'campana','a':'estante-agudo'}
def lineas(clave,lista): return f'{clave}s={len(lista)}\n'+''.join(f'{clave}={NOMBRE[t]};{h};{q};{d};12;1\n' for t,h,q,d in lista)
def texto(activo): return (f'activo={activo}\n'+lineas('banda',PRUEBA[:3])+lineas('firma',PRUEBA[3:5])+lineas('sala',PRUEBA[5:])).encode() # repartidas en las tres capas
def analogico(t,f0,q,db,f):
    x=1j*f/f0;A=10**(db/40);r=np.sqrt(A)/q
    if t=='p':return (x*x+x*A/q+1)/(x*x+x/(A*q)+1)
    return A*(x*x+r*x+A)/(A*x*x+r*x+1) if t=='g' else A*(A*x*x+r*x+1)/(x*x+r*x+A)
try:
    open(A,'wb').write(texto(1)); time.sleep(2.5); on=medir('encendido')
    open(A,'wb').write(texto(0)); time.sleep(2.5); off=medir('apagado')
finally: open(A,'wb').write(orig)
f=np.maximum(g,1);T=1
for x_ in PRUEBA: T=T*analogico(*x_,f)
T=20*np.log10(abs(T));T-=T[(g>10)&(g<21000)].max()
s=lambda H,q:20*np.log10(np.sqrt((abs(H[abs(g-q)<=max(6,q*.02)])**2).mean()))
print('Hz    apagado  encendido  esperado')
for q in Q: print(f'{q:6d} {s(off,q):+7.2f} {s(on,q):+9.2f} {T[abs(g-q)<=max(6,q*.02)].mean():+9.2f}')

"""Cuánto se aparta cada perfil de su curva analógica según la frecuencia de muestreo (diseño actual, sin corrección en agudos)."""
import numpy as np
P={'Bose QC Ultra':(4.5,2.5,-2,6,-4),'Hi-Fi Crystal':(2,2,-2,7,-2),'Bose Bass+':(7.5,1.5,-1.5,6,-4),'Campana 12 kHz +6 Q2':None}
B=[('g',80,.7),('c',290,1.6),('c',2000,1.4),('c',5000,2.4),('a',9000,.7)]
f=np.geomspace(20,20000,4000)
def analog(t,f0,q,db):
    A=10**(db/40);s=1j*f/f0
    if t=='c':return (s*s+s*A/q+1)/(s*s+s/(A*q)+1)
    r=np.sqrt(A)/q
    return A*(s*s+r*s+A)/(A*s*s+r*s+1) if t=='g' else A*(A*s*s+r*s+1)/(s*s+r*s+A)
def digital(t,f0,q,db,fs):                       # transformada bilineal con la frecuencia central ajustada = Cookbook
    global f
    g=f;f=np.tan(np.pi*g/fs)/np.tan(np.pi*f0/fs)*f0;h=analog(t,f0,q,db);f=g;return h
for n,g in P.items():
    b=[(t,h,q,d) for (t,h,q),d in zip(B,g)] if g else [('c',12000,2,6)]
    a=sum(20*np.log10(abs(analog(*x))) for x in b);l=[]
    for fs in (44100,48000,88200,96000,176400,192000):
        e=sum(20*np.log10(abs(digital(*x,fs))) for x in b)-a;i=abs(e).argmax();u=abs(e[f<10000]).max()
        l.append(f'{fs/1000:g}k: {abs(e).max():.2f} dB en {f[i]/1000:.1f}k (hasta 10k {u:.2f})')
    print(n,'|',' | '.join(l))

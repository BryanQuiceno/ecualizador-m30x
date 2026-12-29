// ¿Altera la señal la salida virtual? Envía ruido y compara lo recogido muestra a muestra. No suena ni cambia ajustes.
#include <windows.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <endpointvolume.h>
#include <functiondiscoverykeys_devpkey.h>
#include <cstdio>
#include <cmath>
#include <string>
#include <vector>
#include <random>
#pragma comment(lib,"ole32")
#define T(x) do{HRESULT h=(x);if(FAILED(h)){printf("ERROR %s 0x%08lX\n",#x,h);return 1;}}while(0)
static const PROPERTYKEY FORMATO={{0xf19f064d,0x82c,0x4e27,{0xbc,0x73,0x68,0x82,0xa1,0xbb,0x8e,0x4c}},0};
int probar(IMMDevice*v,double pico,const char*nombre){
 IAudioClient*r,*g;WAVEFORMATEX*f;T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&r));T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&g));T(r->GetMixFormat(&f));
 T(r->Initialize(AUDCLNT_SHAREMODE_SHARED,0,2000000,0,f,0));T(g->Initialize(AUDCLNT_SHAREMODE_SHARED,AUDCLNT_STREAMFLAGS_LOOPBACK,5000000,0,f,0));
 IAudioRenderClient*w;IAudioCaptureClient*q;T(r->GetService(__uuidof(IAudioRenderClient),(void**)&w));T(g->GetService(__uuidof(IAudioCaptureClient),(void**)&q));
 std::mt19937 azar(7);std::uniform_real_distribution<float>u(-1,1);std::vector<float>env,rec;int c=f->nChannels;int cortes=0;
 T(g->Start());T(r->Start());
 for(int i=0;i<500;i++){UINT pad;r->GetCurrentPadding(&pad);UINT o=f->nSamplesPerSec/12;if(pad<o){UINT k=o-pad;BYTE*b;T(w->GetBuffer(k,&b));float*x=(float*)b;for(UINT s=0;s<k*c;s++){x[s]=float(pico*u(azar));env.push_back(x[s]);}w->ReleaseBuffer(k,0);}
  UINT32 p;while(SUCCEEDED(q->GetNextPacketSize(&p))&&p){BYTE*b;UINT32 k;DWORD l;q->GetBuffer(&b,&k,&l,0,0);if((l&AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY)&&!rec.empty())cortes++;float*x=(float*)b;for(UINT s=0;s<k*c;s++)rec.push_back(l&AUDCLNT_BUFFERFLAGS_SILENT?0:x[s]);q->ReleaseBuffer(k);}Sleep(5);}
 r->Stop();g->Stop();
 // alinear: busca el trozo env[A..A+64) dentro de lo recogido por correlación
 size_t A=(f->nSamplesPerSec/2)*c,mejor=0;double mc=-2;
 for(size_t d=0;d+A+512*c<rec.size()&&d<(size_t)f->nSamplesPerSec*c;d+=c){double s=0,e1=0,e2=0;for(int j=0;j<256;j++){double a=env[A+j],b=rec[A+j+d-0];s+=a*b;e1+=a*a;e2+=b*b;}double k=e2>0?s/sqrt(e1*e2):0;if(k>mc){mc=k;mejor=d;}}
 double e=0,d2=0,ab=0,mx=0;size_t n=0,ig=0;for(size_t i=A;i<env.size()&&i+mejor<rec.size();i++){double a=env[i],b=rec[i+mejor];e+=a*a;ab+=a*b;d2+=(a-b)*(a-b);mx=fmax(mx,fabs(a-b));ig+=a==b;n++;}
 printf("%-18s ganancia %+.4f dB  identicas %.3f%% de %zu  error %s%.1f dB bajo la senal  maximo %.2g  cortes %d\n",nombre,20*log10(ab/e),100.*ig/n,n,d2>0?"":"NINGUNO ",d2>0?10*log10(e/d2):0.,mx,cortes);
 r->Release();g->Release();return 0;}
int main(){CoInitializeEx(0,COINIT_MULTITHREADED);IMMDeviceEnumerator*e;T(CoCreateInstance(__uuidof(MMDeviceEnumerator),0,CLSCTX_ALL,__uuidof(IMMDeviceEnumerator),(void**)&e));
 IMMDeviceCollection*c;T(e->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,&c));UINT n;c->GetCount(&n);IMMDevice*v=0;
 for(UINT i=0;i<n;i++){IMMDevice*d;c->Item(i,&d);IPropertyStore*p;d->OpenPropertyStore(STGM_READ,&p);PROPVARIANT a,b;PropVariantInit(&a);PropVariantInit(&b);p->GetValue(PKEY_Device_FriendlyName,&a);p->GetValue(FORMATO,&b);std::wstring m=a.pwszVal;bool st=m.find(L"Steam Streaming Speakers")!=m.npos;
  if(!st&&m.find(L"Focusrite")==m.npos)continue;if(st)v=d;
  auto*w=(WAVEFORMATEXTENSIBLE*)b.blob.pBlobData;IAudioEndpointVolume*vol;float s=0;BOOL mu=0;d->Activate(__uuidof(IAudioEndpointVolume),CLSCTX_ALL,0,(void**)&vol);vol->GetMasterVolumeLevel(&s);vol->GetMute(&mu);
  printf("%ls: %lu Hz, %u bits (validos %u), volumen %.2f dB, silenciado %d\n",m.c_str(),w->Format.nSamplesPerSec,w->Format.wBitsPerSample,w->Format.cbSize>=22?w->Samples.wValidBitsPerSample:w->Format.wBitsPerSample,s,mu);
  IAudioClient*k;d->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&k);
  for(DWORD hz:{44100,48000,96000})for(WORD bits:{16,24,32}){WAVEFORMATEXTENSIBLE x={};x.Format={WAVE_FORMAT_EXTENSIBLE,2,hz,hz*2*bits/8,WORD(2*bits/8),bits,22};x.Samples.wValidBitsPerSample=bits;x.dwChannelMask=3;x.SubFormat={1,0,0x10,{0x80,0,0,0xaa,0,0x38,0x9b,0x71}};if(k->IsFormatSupported(AUDCLNT_SHAREMODE_EXCLUSIVE,&x.Format,0)==S_OK)printf("   admite %lu Hz / %u bits\n",hz,bits);}}
 if(!v)return 1;
 probar(v,.5,"pico -6 dB");probar(v,.001,"pico -60 dB");probar(v,.00001,"pico -100 dB");probar(v,.95,"pico -0,4 dB");probar(v,1.0,"pico 0 dB");return 0;}

#include <windows.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <cstdio>
#include <cmath>
#include <string>
#pragma comment(lib,"ole32")
#define T(x) do{HRESULT h=(x);if(FAILED(h)){printf("ERROR %s 0x%08lX\n",#x,h);return 1;}}while(0)
int main(){ CoInitializeEx(0,COINIT_MULTITHREADED); IMMDeviceEnumerator*e; T(CoCreateInstance(__uuidof(MMDeviceEnumerator),0,CLSCTX_ALL,__uuidof(IMMDeviceEnumerator),(void**)&e));
 IMMDeviceCollection*c; T(e->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,&c)); UINT n; c->GetCount(&n); IMMDevice*v=0;
 for(UINT i=0;i<n;i++){IMMDevice*d;c->Item(i,&d);IPropertyStore*p;d->OpenPropertyStore(STGM_READ,&p);PROPVARIANT a;PropVariantInit(&a);p->GetValue(PKEY_Device_FriendlyName,&a);
  IAudioClient*k;WAVEFORMATEX*f=0;d->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&k);k->GetMixFormat(&f);printf("salida: %ls  %lu Hz %u canales\n",a.pwszVal,f->nSamplesPerSec,f->nChannels);
  if(std::wstring(a.pwszVal).find(L"Steam Streaming Speakers")!=std::wstring::npos)v=d;}
 if(!v){puts("no hay salida virtual");return 1;}
 IAudioClient*r,*g;WAVEFORMATEX*f; T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&r));T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&g));T(r->GetMixFormat(&f));
 T(r->Initialize(AUDCLNT_SHAREMODE_SHARED,0,2000000,0,f,0));T(g->Initialize(AUDCLNT_SHAREMODE_SHARED,AUDCLNT_STREAMFLAGS_LOOPBACK,2000000,0,f,0));
 IAudioRenderClient*w;IAudioCaptureClient*q;T(r->GetService(__uuidof(IAudioRenderClient),(void**)&w));T(g->GetService(__uuidof(IAudioCaptureClient),(void**)&q));
 UINT cap;r->GetBufferSize(&cap);double fase=0;double suma=0;long long m=0;LARGE_INTEGER F,t0,t1;QueryPerformanceFrequency(&F);double latencia=-1;
 T(g->Start());T(r->Start());QueryPerformanceCounter(&t0);
 for(int i=0;i<300;i++){UINT pad;r->GetCurrentPadding(&pad);UINT objetivo=f->nSamplesPerSec/50;if(pad<objetivo){UINT k=objetivo-pad;BYTE*b;T(w->GetBuffer(k,&b));float*x=(float*)b;for(UINT s=0;s<k;s++){float y=float(.25*sin(fase));fase+=6.283185307*1000/f->nSamplesPerSec;for(int z=0;z<f->nChannels;z++)*x++=y;}w->ReleaseBuffer(k,0);}
  UINT32 p;while(SUCCEEDED(q->GetNextPacketSize(&p))&&p){BYTE*b;UINT32 k;DWORD fl;q->GetBuffer(&b,&k,&fl,0,0);float*x=(float*)b;if(!(fl&AUDCLNT_BUFFERFLAGS_SILENT))for(UINT s=0;s<k;s++){double y=x[s*f->nChannels];if(latencia<0&&fabs(y)>.001){QueryPerformanceCounter(&t1);latencia=1000.*(t1.QuadPart-t0.QuadPart)/F.QuadPart;}if(i>150){suma+=y*y;m++;}}q->ReleaseBuffer(k);}
  Sleep(5);}
 r->Stop();g->Stop();printf("enviado -15.05 dBFS RMS, recogido %.2f dBFS RMS en %lld muestras; primer sonido a los %.0f ms\n",m&&suma>0?10*log10(suma/m):-999.,m,latencia);return 0;}

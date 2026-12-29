// Pasa un fichero float32 estéreo por la salida virtual y guarda lo recogido. No suena ni cambia ajustes.
// Uso: pasar.exe <hz del fichero> <entrada.f32> <salida.f32> [aparato, p. ej. Focusrite: ahi SI suena]   (si hz no es el de la salida, convierte Windows)
#include <windows.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <cstdio>
#include <cstdlib>
#include <string>
#include <vector>
#include <algorithm>
#pragma comment(lib,"ole32")
#define T(x) do{HRESULT hr_=(x);if(FAILED(hr_)){printf("ERROR %s 0x%08lX\n",#x,hr_);return 1;}}while(0)
int main(int na,char**a){std::wstring aparato=L"Steam Streaming Speakers";if(na>4)aparato.assign(a[4],a[4]+strlen(a[4]));CoInitializeEx(0,COINIT_MULTITHREADED);DWORD hz=atoi(a[1]);std::vector<float>e,s;FILE*f=fopen(a[2],"rb");if(!f)return 1;fseek(f,0,SEEK_END);e.resize(ftell(f)/4);rewind(f);fread(e.data(),4,e.size(),f);fclose(f);
 IMMDeviceEnumerator*n;T(CoCreateInstance(__uuidof(MMDeviceEnumerator),0,CLSCTX_ALL,__uuidof(IMMDeviceEnumerator),(void**)&n));IMMDeviceCollection*c;T(n->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,&c));UINT k;c->GetCount(&k);IMMDevice*v=0;
 for(UINT i=0;i<k;i++){IMMDevice*d;c->Item(i,&d);IPropertyStore*p;d->OpenPropertyStore(STGM_READ,&p);PROPVARIANT x;PropVariantInit(&x);p->GetValue(PKEY_Device_FriendlyName,&x);if(std::wstring(x.pwszVal).find(aparato)!=std::wstring::npos)v=d;}if(!v)return 1;
 IAudioClient*r,*g;WAVEFORMATEX*m;T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&r));T(v->Activate(__uuidof(IAudioClient),CLSCTX_ALL,0,(void**)&g));T(g->GetMixFormat(&m));
 WAVEFORMATEX w={3,2,hz,hz*8,8,32,0};DWORD o=hz==m->nSamplesPerSec?0:AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM|AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
 T(r->Initialize(AUDCLNT_SHAREMODE_SHARED,o,2000000,0,&w,0));T(g->Initialize(AUDCLNT_SHAREMODE_SHARED,AUDCLNT_STREAMFLAGS_LOOPBACK,5000000,0,m,0));IAudioRenderClient*R;IAudioCaptureClient*G;T(r->GetService(__uuidof(IAudioRenderClient),(void**)&R));T(g->GetService(__uuidof(IAudioCaptureClient),(void**)&G));
 size_t t=0;int cola=0;T(g->Start());T(r->Start());while(cola<60){UINT p;r->GetCurrentPadding(&p);UINT q=hz/12;if(p<q&&t<e.size()){UINT h=(UINT)std::min<size_t>(q-p,(e.size()-t)/2);BYTE*b;T(R->GetBuffer(h,&b));memcpy(b,&e[t],h*8);R->ReleaseBuffer(h,0);t+=h*2;}if(t>=e.size())cola++;
  UINT32 z;while(SUCCEEDED(G->GetNextPacketSize(&z))&&z){BYTE*b;UINT32 h;DWORD l;G->GetBuffer(&b,&h,&l,0,0);float*x=(float*)b;for(UINT i=0;i<h*2;i++)s.push_back(l&AUDCLNT_BUFFERFLAGS_SILENT?0:x[i]);G->ReleaseBuffer(h);}Sleep(5);}
 f=fopen(a[3],"wb");fwrite(s.data(),4,s.size(),f);fclose(f);printf("%lu -> %lu Hz, %zu tramas\n",hz,m->nSamplesPerSec,s.size()/2);return 0;}

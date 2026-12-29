#define WINVER 0x0A00
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <wrl/client.h>
#include <cstdio>
#include <string>
#include <thread>
using Microsoft::WRL::ComPtr;
constexpr GUID CLS={0x71c33b5d,0xd35a,0x44a7,{0xbb,0xab,0x1c,0x28,0xd4,0xa4,0xba,0xec}};
#define HR(x) do{HRESULT hres=(x);if(FAILED(hres)){printf("line %d HRESULT %08lx\n",__LINE__,hres);return hres;}}while(0)
struct Cam:IMFAttributes{
 virtual HRESULT STDMETHODCALLTYPE AddDeviceSourceInfo(LPCWSTR)=0;
 virtual HRESULT STDMETHODCALLTYPE AddProperty(void*,int,const BYTE*,ULONG)=0;
 virtual HRESULT STDMETHODCALLTYPE AddRegistryEntry(LPCWSTR,LPCWSTR,DWORD,const BYTE*,ULONG)=0;
 virtual HRESULT STDMETHODCALLTYPE Start(IMFAsyncCallback*)=0;
 virtual HRESULT STDMETHODCALLTYPE Stop()=0;
 virtual HRESULT STDMETHODCALLTYPE Remove()=0;
};
HRESULT run(){
 HMODULE lib=LoadLibraryExW(L"mfsensorgroup.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);if(!lib)return HRESULT_FROM_WIN32(GetLastError());
 using Create=HRESULT(WINAPI*)(int,int,int,LPCWSTR,LPCWSTR,const GUID*,ULONG,Cam**);
 auto create=(Create)GetProcAddress(lib,"MFCreateVirtualCamera");if(!create)return E_NOTIMPL;
 ComPtr<Cam> c;HR(create(0,0,0,L"RS Phone Camera",L"{71C33B5D-D35A-44A7-BBAB-1C28D4A4BAEC}",nullptr,0,&c));
 HR(c->Start(nullptr));char x;DWORD n;ReadFile(GetStdHandle(STD_INPUT_HANDLE),&x,1,&n,nullptr);c->Stop();return c->Remove();
}
int main(int argc,char**argv){
 HR(CoInitializeEx(nullptr,COINIT_MULTITHREADED));HR(MFStartup(MF_VERSION));
 HRESULT hr=run();
 MFShutdown();CoUninitialize();return hr;
}

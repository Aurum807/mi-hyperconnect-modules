#define WINVER 0x0A00
#define _WIN32_WINNT 0x0A00
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mferror.h>
#include <wrl/client.h>
#include <atomic>
#include <mutex>
#include <cstdio>
#include <new>
using Microsoft::WRL::ComPtr;
constexpr GUID CLS={0x71c33b5d,0xd35a,0x44a7,{0xbb,0xab,0x1c,0x28,0xd4,0xa4,0xba,0xec}};
constexpr GUID STRID={0x11bd5120,0xd124,0x446b,{0x88,0xe6,0x17,0x06,0x02,0x57,0xff,0xf9}};
constexpr GUID CAT={0x2939e7b8,0xa62e,0x4579,{0xb6,0x74,0xd4,0x07,0x3d,0xfa,0xbb,0xba}};
constexpr GUID CAP={0xfb6c4281,0x0353,0x11d1,{0x90,0x5f,0,0,0xc0,0xcc,0x16,0xba}};
constexpr GUID COLOR={0x17145fd1,0x1b2b,0x423c,{0x80,1,0x2b,0x68,0x33,0xed,0x35,0x88}};
constexpr GUID SHARE={0x1cb378e9,0xb279,0x41d4,{0xaf,0x97,0x34,0xa2,0x43,0xe6,0x83,0x20}};
constexpr GUID STREAM2={0xc5bc37d6,0x75c7,0x46a1,{0xa1,0x32,0x81,0xb5,0xf7,0x23,0xc2,0x0f}};
constexpr GUID ALLOC={0xda62b958,0x3a38,0x4a97,{0xbd,0x27,0x14,0x9c,0x64,0x0c,0x07,0x71}};
struct Stream2:IMFMediaStream{virtual HRESULT STDMETHODCALLTYPE SetStreamState(int)=0;virtual HRESULT STDMETHODCALLTYPE GetStreamState(int*)=0;};
struct Alloc:IUnknown{virtual HRESULT STDMETHODCALLTYPE SetDefaultAllocator(DWORD,IUnknown*)=0;virtual HRESULT STDMETHODCALLTYPE GetAllocatorUsage(DWORD,DWORD*,int*)=0;};
static std::atomic<long> objects{0};
struct Count{Count(){++objects;}~Count(){--objects;}};
#define HR(x) do{HRESULT _hr=(x);if(FAILED(_hr))return _hr;}while(0)
#define M HRESULT STDMETHODCALLTYPE
#define OBJ Count count;std::atomic<ULONG> refs{1};ULONG STDMETHODCALLTYPE AddRef()override{return ++refs;} ULONG STDMETHODCALLTYPE Release()override{auto left=--refs;if(!left)delete this;return left;}
#define QSTART M QueryInterface(REFIID iid,void**out)override{if(!out)return E_POINTER;*out=nullptr;
#define QEND if(!*out)return E_NOINTERFACE;AddRef();return S_OK;}
#define EVENTS ComPtr<IMFMediaEventQueue> q; \
M GetEvent(DWORD f,IMFMediaEvent**v)override{return q->GetEvent(f,v);} \
M BeginGetEvent(IMFAsyncCallback*c,IUnknown*s)override{return q->BeginGetEvent(c,s);} \
M EndGetEvent(IMFAsyncResult*r,IMFMediaEvent**v)override{return q->EndGetEvent(r,v);} \
M QueueEvent(MediaEventType t,REFGUID g,HRESULT h,const PROPVARIANT*v)override{return q->QueueEventParamVar(t,g,h,v);}
constexpr DWORD bytes=640*480*3/2;
class Stream final:public Stream2{
public:
 OBJ EVENTS
 ComPtr<IMFMediaSource> parent;ComPtr<IMFStreamDescriptor> desc;
 std::recursive_mutex mu;int state=0;HANDLE pipe=INVALID_HANDLE_VALUE;ULONGLONG last=0;
 QSTART if(iid==IID_IUnknown||iid==IID_IMFMediaStream||iid==STREAM2||iid==IID_IMFMediaEventGenerator)*out=static_cast<Stream2*>(this);QEND
 HRESULT init(){
 HR(MFCreateEventQueue(&q));ComPtr<IMFMediaType> t;HR(MFCreateMediaType(&t));
 HR(t->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video));HR(t->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_NV12));
 HR(MFSetAttributeSize(t.Get(),MF_MT_FRAME_SIZE,640,480));HR(MFSetAttributeRatio(t.Get(),MF_MT_FRAME_RATE,15,1));
 HR(MFSetAttributeRatio(t.Get(),MF_MT_PIXEL_ASPECT_RATIO,1,1));HR(t->SetUINT32(MF_MT_INTERLACE_MODE,MFVideoInterlace_Progressive));
 HR(t->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT,TRUE));HR(t->SetUINT32(MF_MT_DEFAULT_STRIDE,640));HR(t->SetUINT32(MF_MT_SAMPLE_SIZE,bytes));
 HR(t->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES,1));IMFMediaType* raw=t.Get();HR(MFCreateStreamDescriptor(0,1,&raw,&desc));
 HR(desc->SetUINT32(STRID,0));HR(desc->SetGUID(CAT,CAP));HR(desc->SetUINT32(COLOR,1));HR(desc->SetUINT32(SHARE,1));
 ComPtr<IMFMediaTypeHandler> h;HR(desc->GetMediaTypeHandler(&h));return h->SetCurrentMediaType(t.Get());}
 M GetMediaSource(IMFMediaSource**p)override{std::lock_guard l(mu);if(!parent)return MF_E_SHUTDOWN;return parent.CopyTo(p);}
 M GetStreamDescriptor(IMFStreamDescriptor**d)override{return desc.CopyTo(d);}
 M SetStreamState(int s)override{std::lock_guard l(mu);if(s<0||s>2)return E_INVALIDARG;state=s;if(s==0)disconnect();return S_OK;}
 M GetStreamState(int*s)override{std::lock_guard l(mu);if(!s)return E_POINTER;*s=state;return S_OK;}
 void disconnect(){if(pipe!=INVALID_HANDLE_VALUE){CloseHandle(pipe);pipe=INVALID_HANDLE_VALUE;}}
 ~Stream(){disconnect();}
 bool readFrame(BYTE* dst){
 if(pipe==INVALID_HANDLE_VALUE)pipe=CreateFileW(L"\\\\.\\pipe\\RSPhoneFrame-71c33b5d",GENERIC_READ,0,nullptr,OPEN_EXISTING,FILE_FLAG_OVERLAPPED|SECURITY_SQOS_PRESENT|SECURITY_ANONYMOUS,nullptr);
 if(pipe==INVALID_HANDLE_VALUE){return false;}
 OVERLAPPED ov{};ov.hEvent=CreateEventW(nullptr,TRUE,FALSE,nullptr);if(!ov.hEvent)return false;
 DWORD n=0;bool ok=ReadFile(pipe,dst,bytes,&n,&ov);
 if(!ok&&GetLastError()==ERROR_IO_PENDING){
 if(WaitForSingleObject(ov.hEvent,105)!=WAIT_OBJECT_0)CancelIoEx(pipe,&ov);
 ok=GetOverlappedResult(pipe,&ov,&n,TRUE);}
 CloseHandle(ov.hEvent);if(!ok||n!=bytes){disconnect();return false;}return true;}
 M RequestSample(IUnknown* token)override{
 std::lock_guard l(mu);if(state!=2)return MF_E_INVALIDREQUEST;
 auto tick=GetTickCount64();if(last+66>tick)Sleep((DWORD)(last+66-tick));
 ComPtr<IMFSample>s;ComPtr<IMFMediaBuffer>b;HR(MFCreateSample(&s));HR(MFCreateMemoryBuffer(bytes,&b));
 BYTE*dst=nullptr;HR(b->Lock(&dst,nullptr,nullptr));
 if(!readFrame(dst)){memset(dst,16,307200);memset(dst+307200,128,153600);}
 HR(b->Unlock());HR(b->SetCurrentLength(bytes));HR(s->AddBuffer(b.Get()));
 last=GetTickCount64();HR(s->SetSampleTime(MFGetSystemTime()));HR(s->SetSampleDuration(10000000/15));
 if(token)HR(s->SetUnknown(MFSampleExtension_Token,token));
 return q->QueueEventParamUnk(MEMediaSample,GUID_NULL,S_OK,s.Get());}
};
class Source final:public IMFMediaSourceEx,public IMFGetService,public Alloc{
public:
 OBJ EVENTS
 ComPtr<Stream> stream;ComPtr<IMFAttributes> attrs;ComPtr<IMFPresentationDescriptor> pd;
 bool shutdown=false,seen=false;std::recursive_mutex mu;
 QSTART if(iid==IID_IUnknown||iid==IID_IMFMediaSource||iid==IID_IMFMediaSourceEx||iid==IID_IMFMediaEventGenerator)*out=static_cast<IMFMediaSourceEx*>(this);
 if(iid==IID_IMFGetService)*out=static_cast<IMFGetService*>(this);
 if(iid==ALLOC)*out=static_cast<Alloc*>(this);QEND
 HRESULT init(IMFAttributes*a){
 HR(MFCreateEventQueue(&q));HR(MFCreateAttributes(&attrs,4));HR(a->CopyAllItems(attrs.Get()));
 HR(attrs->SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE,MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID));
 stream.Attach(new(std::nothrow) Stream);if(!stream)return E_OUTOFMEMORY;HR(stream->init());
 IMFStreamDescriptor* sd=stream->desc.Get();HR(MFCreatePresentationDescriptor(1,&sd,&pd));HR(pd->SelectStream(0));return S_OK;}
 M GetCharacteristics(DWORD*d)override{if(!d)return E_POINTER;*d=MFMEDIASOURCE_IS_LIVE;return S_OK;}
 M CreatePresentationDescriptor(IMFPresentationDescriptor**v)override{return pd->Clone(v);}
 M GetSourceAttributes(IMFAttributes**v)override{return attrs.CopyTo(v);}
 M GetStreamAttributes(DWORD id,IMFAttributes**v)override{if(id)return MF_E_INVALIDSTREAMNUMBER;return stream->desc.CopyTo(v);}
 M SetD3DManager(IUnknown*)override{return S_OK;}
 M GetService(REFGUID,REFIID,LPVOID*p)override{if(p)*p=nullptr;return MF_E_UNSUPPORTED_SERVICE;}
 M SetDefaultAllocator(DWORD,IUnknown*)override{return S_OK;}
 M GetAllocatorUsage(DWORD id,DWORD*input,int*usage)override{if(!usage||!input)return E_POINTER;if(id)return MF_E_INVALIDSTREAMNUMBER;*input=0;*usage=1;return S_OK;}
 M Start(IMFPresentationDescriptor* deselected,const GUID*fmt,const PROPVARIANT*pos)override{
 std::lock_guard l(mu);if(shutdown)return MF_E_SHUTDOWN;if(!deselected||!pos)return E_INVALIDARG;if(fmt&&*fmt!=GUID_NULL)return MF_E_UNSUPPORTED_TIME_FORMAT;
 {std::lock_guard sl(stream->mu);stream->parent=static_cast<IMFMediaSource*>(this);stream->SetStreamState(2);}
 HR(q->QueueEventParamUnk(seen?MEUpdatedStream:MENewStream,GUID_NULL,S_OK,stream.Get()));seen=true;
 PROPVARIANT v{};v.vt=VT_I8;v.hVal.QuadPart=MFGetSystemTime();
 HR(stream->QueueEvent(MEStreamStarted,GUID_NULL,S_OK,&v));return QueueEvent(MESourceStarted,GUID_NULL,S_OK,&v);}
 M Stop()override{std::lock_guard l(mu);if(shutdown)return MF_E_SHUTDOWN;stream->SetStreamState(0);HR(stream->QueueEvent(MEStreamStopped,GUID_NULL,S_OK,nullptr));return QueueEvent(MESourceStopped,GUID_NULL,S_OK,nullptr);}
 M Pause()override{return MF_E_INVALID_STATE_TRANSITION;}
 M Shutdown()override{std::lock_guard l(mu);if(shutdown)return S_OK;shutdown=true;{std::lock_guard sl(stream->mu);stream->SetStreamState(0);stream->parent.Reset();}stream->q->Shutdown();return q->Shutdown();}
};
class Activate final:public IMFActivate{
public:
 OBJ ComPtr<IMFAttributes> store;ComPtr<Source> src;std::recursive_mutex mu;
 QSTART if(iid==IID_IUnknown||iid==IID_IMFActivate||iid==IID_IMFAttributes)*out=static_cast<IMFActivate*>(this);QEND
 #include "attrs.inc"
 M ActivateObject(REFIID iid,void**o)override{std::lock_guard l(mu);if(!src){ComPtr<Source> t;t.Attach(new(std::nothrow) Source);if(!t)return E_OUTOFMEMORY;HR(t->init(store.Get()));src=t;}return src->QueryInterface(iid,o);}
 M ShutdownObject()override{std::lock_guard l(mu);if(src)src->Shutdown();src.Reset();return S_OK;}
 M DetachObject()override{std::lock_guard l(mu);src.Reset();return S_OK;}
};
class Factory final:public IClassFactory{
public:
 OBJ QSTART if(iid==IID_IUnknown||iid==IID_IClassFactory)*out=static_cast<IClassFactory*>(this);QEND
 M LockServer(BOOL b)override{objects+=b?1:-1;return S_OK;}
 M CreateInstance(IUnknown*outer,REFIID iid,void**out)override{if(outer)return CLASS_E_NOAGGREGATION;
 ComPtr<Activate> a;a.Attach(new(std::nothrow) Activate);if(!a)return E_OUTOFMEMORY;HR(MFCreateAttributes(&a->store,5));return a->QueryInterface(iid,out);}
};
HRESULT WINAPI DllGetClassObject(REFCLSID cls,REFIID iid,void**out){
 if(cls!=CLS)return CLASS_E_CLASSNOTAVAILABLE;ComPtr<Factory> f;f.Attach(new(std::nothrow) Factory);if(!f)return E_OUTOFMEMORY;return f->QueryInterface(iid,out);}
HRESULT WINAPI DllCanUnloadNow(){return objects?S_FALSE:S_OK;}






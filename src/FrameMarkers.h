#pragma once
#include <windows.h>
#include <evntrace.h>
#include <evntcons.h>
#include <tdh.h>
#include <process.h>
#include <array>
#include <cmath>
#include <cfloat>
#include <cstring>
#include <cwchar>
#include <initializer_list>
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "tdh.lib")

namespace markers {
// Intel-PresentMon PresentFrameType wire format, including AMD's DX12 FSR
// swapchain. https://github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Intel_PresentMon.h
constexpr GUID provider = {0xecaa4712,0x4644,0x442f,{0xb9,0x4c,0xa3,0x2f,0x6c,0xf8,0xa4,0x99}};
// NVIDIA PCL marker IDs: github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Nvidia_PCL.h
constexpr GUID pclProvider = {0x0d216f06,0x82a6,0x4d49,{0xbc,0x4f,0x8f,0x38,0xae,0x56,0xef,0xab}};
enum class Kind : BYTE { ignored=0, original=1, xefg=50, fsr=101 };
using Time = ULONGLONG;

inline Kind decode(const EVENT_RECORD& e, DWORD pid, const GUID& source) {
    const auto& h = e.EventHeader;
    const auto& d = h.EventDescriptor;
    // Only application present markers. A driver flip event may belong to
    // another process and cannot be associated by its header PID alone.
    if (!pid || h.ProcessId != pid || !IsEqualGUID(h.ProviderId, source) ||
        d.Id != 1 || d.Version > 1 || !e.UserData ||
        e.UserDataLength != (d.Version == 0 ? 5 : 9)) return Kind::ignored;
    const auto type = static_cast<Kind>(static_cast<const BYTE*>(e.UserData)[4]);
    return type == Kind::original || type == Kind::xefg || type == Kind::fsr
        ? type : Kind::ignored;
}

// Per-frame events a game reports through Intel XeLL, on any GPU. Only the two
// start events are used: AppSimulationStart and AppPresentStart.
constexpr ULONGLONG frameTypesKeyword = 0x1, applicationKeyword = 0x20;
enum class AppEvent { none, simulation, present };
inline AppEvent decodeApp(const EVENT_RECORD& e, DWORD pid, const GUID& source, DWORD& frame) {
    const auto& h = e.EventHeader;
    const auto& d = h.EventDescriptor;
    if (!pid || h.ProcessId != pid || !IsEqualGUID(h.ProviderId, source) ||
        d.Version != 0 || (d.Id != 52 && d.Id != 56) || !e.UserData ||
        e.UserDataLength != sizeof(frame)) return AppEvent::none;
    memcpy(&frame, e.UserData, sizeof(frame));
    return d.Id == 52 ? AppEvent::simulation : AppEvent::present;
}

inline Time micros(Time ticks) {
    static const Time frequency = [] {
        LARGE_INTEGER f{};
        QueryPerformanceFrequency(&f);
        return static_cast<Time>(f.QuadPart);
    }();
    return ticks / frequency * 1000000 + ticks % frequency * 1000000 / frequency;
}
inline Time now() {
    LARGE_INTEGER t{};
    QueryPerformanceCounter(&t);
    return micros(t.QuadPart);
}

struct Window {
    std::array<Time,1024> originals{};
    size_t head = 0, count = 0;
    Time last = 0, generated = 0;
    unsigned confirmations = 0, consecutiveOriginals = 0;
    Kind vendor = Kind::ignored;

    void add(Time t, Kind kind) {
        if (kind == Kind::ignored || !t || t < last) return;
        if ((last && t-last > 500000) ||
            (kind != Kind::original && vendor != Kind::ignored && vendor != kind))
            *this = {};
        last = t;
        if (kind != Kind::original) {
            if (consecutiveOriginals >= 4 || t-generated > 500000) {
                confirmations = 0;
                count = head = 0;
            }
            vendor = kind;
            generated = t;
            consecutiveOriginals = 0;
            if (confirmations < 3) ++confirmations;
            return;
        }
        ++consecutiveOriginals;
        if (count == originals.size()) {
            head = (head+1) % originals.size();
            --count;
        }
        originals[(head+count++) % originals.size()] = t;
        while (count && t-originals[head] > 1000000) {
            head = (head+1) % originals.size();
            --count;
        }
    }

    FLOAT select(Time t, FLOAT fallback) const {
        // Use the timestamps at the producer, never ETW buffer arrival times.
        // No multiplier, Reflex data or RTSS total is needed for typed frames.
        if (!generated || t < last || t-generated > 600000) return fallback;
        if (consecutiveOriginals >= 4) return FLT_MAX;
        if (confirmations < 3 || count < 4) return fallback;
        const Time end = originals[(head+count-1) % originals.size()];
        const Time elapsed = end-originals[head];
        if (t-end > 600000 || elapsed < 450000) return fallback;
        double fps = (count-1)*1000000.0 / elapsed;
        return fps >= 5 && fps < 1000 ? static_cast<FLOAT>(std::round(fps)) : FLT_MAX;
    }
};

// NVIDIA uses TraceLogging. Validate the actual field names and types once
// per schema, then decode the common two-field event without TDH on each frame.
struct PclDecoder {
    std::array<BYTE,512> schema{};
    USHORT size = 0;
    bool markerFirst = true;

    bool matches(EVENT_RECORD& e) {
        if (!e.UserData || e.UserDataLength != 12 || !e.ExtendedData) return false;
        for (USHORT i=0; i<e.ExtendedDataCount; ++i) {
            const auto& item = e.ExtendedData[i];
            if (item.ExtType != EVENT_HEADER_EXT_TYPE_EVENT_SCHEMA_TL) continue;
            const auto* bytes = reinterpret_cast<const BYTE*>(static_cast<ULONG_PTR>(item.DataPtr));
            if (!bytes || !item.DataSize || item.DataSize > schema.size()) return false;
            if (item.DataSize == size && !memcmp(bytes,schema.data(),size)) return true;
            alignas(TRACE_EVENT_INFO) BYTE buffer[4096]{};
            ULONG length = sizeof(buffer);
            auto* info = reinterpret_cast<TRACE_EVENT_INFO*>(buffer);
            if (TdhGetEventInformation(&e,0,nullptr,info,&length)!=ERROR_SUCCESS ||
                info->TopLevelPropertyCount!=2 || !info->EventNameOffset) return false;
            auto named = [&](ULONG offset,const wchar_t* name) {
                const size_t len = (wcslen(name)+1)*sizeof(wchar_t);
                return offset<length && len<=length-offset && !memcmp(buffer+offset,name,len);
            };
            if (!named(info->EventNameOffset,L"PCLStatsEvent") &&
                !named(info->EventNameOffset,L"ReflexStatsEvent")) return false;
            auto* props = info->EventPropertyInfoArray;
            const int m = named(props[0].NameOffset,L"Marker") ? 0 : 1;
            if (!named(props[m].NameOffset,L"Marker") || !named(props[1-m].NameOffset,L"FrameID") ||
                props[m].nonStructType.InType != TDH_INTYPE_UINT32 ||
                props[1-m].nonStructType.InType != TDH_INTYPE_UINT64) return false;
            markerFirst = m == 0;
            size = item.DataSize;
            memcpy(schema.data(),bytes,size);
            return true;
        }
        return false;
    }
    bool decodeStart(EVENT_RECORD& e, DWORD pid, ULONGLONG& id, DWORD& marker) {
        if (!pid || e.EventHeader.ProcessId!=pid ||
            !IsEqualGUID(e.EventHeader.ProviderId,pclProvider) || !matches(e)) return false;
        const auto* data = static_cast<const BYTE*>(e.UserData);
        memcpy(&marker,data+(markerFirst ? 0 : 8),sizeof(marker));
        // PresentStart comes from the game, OutOfBandPresentStart from the frame
        // generator. The matching End markers would double-count.
        if (marker!=4 && marker!=11) return false;
        memcpy(&id,data+(markerFirst ? 4 : 0),sizeof(id));
        return true;
    }
};

struct PclWindow {
    Window distinct;
    Time lastEvent = 0, lastRepeat = 0;
    ULONGLONG previous = 0;
    unsigned repeatGroups = 0, singles = 0;
    bool repeated = false;

    void add(Time t, ULONGLONG id) {
        if (!t || t<lastEvent) return;
        if (lastEvent && (t-lastEvent>350000 || id<previous)) *this = {};
        if (lastEvent && id==previous) {
            if (!repeated && repeatGroups<5) ++repeatGroups;
            repeated = true;
            singles = 0;
            lastRepeat = t;
        } else {
            if (lastEvent && !repeated && ++singles>=3) {
                repeatGroups = 0;
                lastRepeat = 0;
            }
            distinct.add(t,Kind::original);
            previous = id;
            repeated = false;
        }
        lastEvent = t;
    }

    FLOAT select(Time t, double total, FLOAT fallback) const {
        if (repeatGroups<5 || !lastRepeat || t<lastEvent || t-lastRepeat>500000 ||
            t-distinct.last>450000 || distinct.count<5) return fallback;
        const Time elapsed=distinct.last-distinct.originals[distinct.head];
        if (elapsed<500000) return fallback;
        const double base = (distinct.count-1)*1000000.0/elapsed;
        if (base<5 || base>=1000 || !(total>=base*1.4 && total<=base*6.6)) return fallback;
        return static_cast<FLOAT>(std::round(base));
    }
};

// The game marks each frame it presents, whichever GPU or frame generator is
// used. Repeated IDs are one frame.
struct GameWindow {
    Window distinct;
    ULONGLONG previous = 0;
    void add(Time t, ULONGLONG id) {
        if (distinct.last && id==previous) return;
        distinct.add(t,Kind::original);
        previous = id;
    }
    double fps(Time t) const {
        if (distinct.count<5 || t<distinct.last || t-distinct.last>450000) return 0;
        const Time elapsed=distinct.last-distinct.originals[distinct.head];
        return elapsed<500000 ? 0 : (distinct.count-1)*1000000.0/elapsed;
    }
};

// One real-time trace owned by the monitoring worker. Neither the callback
// nor the host polling thread holds this lock during ETW control operations.
class Session {
    struct Properties {
        EVENT_TRACE_PROPERTIES p{};
        WCHAR name[128]{};
        Properties() {
            p.Wnode.BufferSize = sizeof(Properties);
            p.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
            p.Wnode.ClientContext = 1; // QPC
            p.LoggerNameOffset = offsetof(Properties,name);
            p.LogFileMode = EVENT_TRACE_REAL_TIME_MODE | EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING;
            p.BufferSize = 8;
            p.MinimumBuffers = 3;
            p.MaximumBuffers = 32; // XeLL writes about ten events per frame.
            p.FlushTimer = 1;
        }
    };
    SRWLOCK lock = SRWLOCK_INIT;
    Window window{};
    PclDecoder decoder{};
    PclWindow pcl{};
    GameWindow game{}, simulated{}, presented{};
    DWORD target = 0;
    GUID source{};
    TRACEHANDLE controller = 0, consumer = INVALID_PROCESSTRACE_HANDLE;
    HANDLE thread = nullptr;
    HANDLE alive = nullptr;
    Time nextFlush = 0, retry = 0;
    ULONG lost = 0;

    static void WINAPI receive(EVENT_RECORD* e) {
        auto& self = *static_cast<Session*>(e->UserContext);
        if (IsEqualGUID(e->EventHeader.ProviderId,pclProvider)) {
            ULONGLONG id = 0;
            DWORD marker = 0;
            if (e->EventHeader.TimeStamp.QuadPart<=0 || !self.decoder.decodeStart(*e,self.target,id,marker)) return;
            const auto t = micros(e->EventHeader.TimeStamp.QuadPart);
            AcquireSRWLockExclusive(&self.lock);
            if (marker==4) self.game.add(t,id);
            else self.pcl.add(t,id);
            ReleaseSRWLockExclusive(&self.lock);
            return;
        }
        if (e->EventHeader.TimeStamp.QuadPart <= 0) return;
        DWORD frame = 0;
        const auto app = decodeApp(*e,self.target,self.source,frame);
        if (app != AppEvent::none) {
            const auto t = micros(e->EventHeader.TimeStamp.QuadPart);
            AcquireSRWLockExclusive(&self.lock);
            (app == AppEvent::simulation ? self.simulated : self.presented).add(t,frame);
            ReleaseSRWLockExclusive(&self.lock);
            return;
        }
        const auto kind = decode(*e,self.target,self.source);
        if (kind == Kind::ignored) return;
        const Time t = micros(e->EventHeader.TimeStamp.QuadPart);
        AcquireSRWLockExclusive(&self.lock);
        self.window.add(t,kind);
        ReleaseSRWLockExclusive(&self.lock);
    }
    static unsigned __stdcall consume(void* arg) {
        auto handle = static_cast<Session*>(arg)->consumer;
        return ProcessTrace(&handle,1,nullptr,nullptr);
    }
    // Windows keeps a trace running after its program crashes, which would block
    // ours until a restart. The marker disappears with its process, so a trace
    // without one was abandoned.
    bool claim(const wchar_t* name) {
        WCHAR marker[128];
        if (swprintf_s(marker,L"Global\\%ls-Owner",name) < 0) return false;
        alive = CreateMutexW(nullptr,FALSE,marker);
        if (alive && GetLastError() != ERROR_ALREADY_EXISTS) return true;
        release();
        return false;
    }
    void release() {
        if (alive) CloseHandle(alive);
        alive = nullptr;
    }
    ULONG start(DWORD pid, const GUID& guid, const wchar_t* name) {
        if (!claim(name)) return ERROR_ALREADY_EXISTS; // Another plugin is using it.
        Properties props;
        TRACEHANDLE handle = 0;
        ULONG error = StartTraceW(&handle,name,&props.p);
        if (error == ERROR_ALREADY_EXISTS) {
            Properties old;
            ControlTraceW(0,name,&old.p,EVENT_TRACE_CONTROL_STOP);
            props = Properties();
            error = StartTraceW(&handle,name,&props.p);
        }
        if (error != ERROR_SUCCESS) return error;
        controller = handle;
        source = guid;
        AcquireSRWLockExclusive(&lock);
        target = pid;
        ReleaseSRWLockExclusive(&lock);
        EVENT_TRACE_LOGFILEW input{};
        input.LoggerName = const_cast<LPWSTR>(name);
        input.ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD |
                                 PROCESS_TRACE_MODE_RAW_TIMESTAMP;
        input.EventRecordCallback = receive;
        input.Context = this;
        consumer = OpenTraceW(&input);
        if (consumer == INVALID_PROCESSTRACE_HANDLE) return GetLastError();
        thread = reinterpret_cast<HANDLE>(_beginthreadex(nullptr,0,consume,this,0,nullptr));
        if (!thread) return ERROR_NOT_ENOUGH_MEMORY;
        EVENT_FILTER_DESCRIPTOR filter{};
        filter.Type = EVENT_FILTER_TYPE_PID;
        filter.Ptr = reinterpret_cast<ULONG_PTR>(&pid);
        filter.Size = sizeof(pid);
        ENABLE_TRACE_PARAMETERS options{};
        options.Version = ENABLE_TRACE_PARAMETERS_VERSION_2;
        options.EnableFilterDesc = &filter;
        options.FilterDescCount = 1;
        error = EnableTraceEx2(controller,&source,EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                               TRACE_LEVEL_INFORMATION,frameTypesKeyword|applicationKeyword,0,0,&options);
        if (IsEqualGUID(source,provider)) {
            ULONG pclError=EnableTraceEx2(controller,&pclProvider,EVENT_CONTROL_CODE_ENABLE_PROVIDER,
                                          TRACE_LEVEL_VERBOSE,0,0,0,&options);
            if (!pclError) return ERROR_SUCCESS;
        }
        return error;
    }
public:
    Session() = default;
    Session(const Session&) = delete;
    void stop() {
        if (controller) {
            Properties props;
            ControlTraceW(controller,nullptr,&props.p,EVENT_TRACE_CONTROL_STOP);
            controller = 0;
        }
        release();
        if (consumer != INVALID_PROCESSTRACE_HANDLE) {
            CloseTrace(consumer);
        }
        if (thread) {
            WaitForSingleObject(thread,INFINITE);
            CloseHandle(thread);
            thread = nullptr;
        }
        consumer = INVALID_PROCESSTRACE_HANDLE;
        AcquireSRWLockExclusive(&lock);
        target = 0;
        window = {};
        pcl = {};
        game = simulated = presented = {};
        decoder = {};
        ReleaseSRWLockExclusive(&lock);
        lost = 0;
        nextFlush = retry = 0;
    }
    ULONG update(DWORD pid, const GUID& guid = provider,
                 const wchar_t* name = L"BaseFPS-PresentFrameType") {
        if (target && (target != pid || WaitForSingleObject(thread,0) != WAIT_TIMEOUT)) stop();
        const auto t = now();
        if (!pid || t < retry) return ERROR_SUCCESS;
        if (!target) {
            ULONG error = start(pid,guid,name);
            if (error != ERROR_SUCCESS) {
                stop();
                retry = t+30000000;
                return error;
            }
            nextFlush = t+180000;
        } else if (t >= nextFlush) {
            Properties props;
            ULONG error = ControlTraceW(controller,nullptr,&props.p,EVENT_TRACE_CONTROL_FLUSH);
            if (error != ERROR_SUCCESS) {
                stop();
                retry = t+5000000;
                return error;
            }
            ULONG totalLost = props.p.EventsLost + props.p.RealTimeBuffersLost;
            AcquireSRWLockExclusive(&lock);
            if (totalLost != lost) { window = {}; pcl = {}; game = simulated = presented = {}; }
            lost = totalLost;
            auto last = window.last > pcl.lastEvent ? window.last : pcl.lastEvent;
            for (const auto* w : {&game,&simulated,&presented})
                if (w->distinct.last > last) last = w->distinct.last;
            nextFlush = t + (last && last+1500000 > t ? 150000 : 500000);
            ReleaseSRWLockExclusive(&lock);
        }
        return ERROR_SUCCESS;
    }
    FLOAT select(DWORD pid, FLOAT fallback, double total = 0) {
        AcquireSRWLockShared(&lock);
        const auto t = now();
        const FLOAT result = pid && pid == target ?
            window.select(t,pcl.select(t,total,fallback)) : fallback;
        ReleaseSRWLockShared(&lock);
        return result;
    }
    bool running() const { return controller != 0; }
    double gameFps(DWORD pid) {
        AcquireSRWLockShared(&lock);
        double result = 0;
        if (pid && pid == target) {
            const auto t = now();
            for (const auto* w : {&simulated,&presented,&game})
                if ((result = w->fps(t)) > 0) break;
        }
        ReleaseSRWLockShared(&lock);
        return result;
    }
};
} // namespace markers

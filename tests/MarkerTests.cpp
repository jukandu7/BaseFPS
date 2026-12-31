#include "../src/FrameMarkers.h"
#include <evntprov.h>
#include <cassert>
#include <cstdio>
#include <cstring>

using namespace markers;

static void testPcl() {
    for(unsigned n=1; n<=6; ++n) {
        PclWindow w;
        for(Time i=0;i<180;++i) {
            for(unsigned j=0;j<n;++j)
                w.add(1000000+(i*n+j)*1000000/(60*n),i+100);
        }
        assert(w.select(4010000,60*n,FLT_MAX)==(n==1?FLT_MAX:60));
        assert(w.select(4010000,60,23)==23);
        assert(w.select(4010000,0,FLT_MAX)==FLT_MAX);
        assert(w.select(4700000,60*n,FLT_MAX)==FLT_MAX);
        for(Time i=0;i<7;++i)w.add(4000000+i*16667,280+i);
        assert(w.select(4120000,60*n,FLT_MAX)==FLT_MAX);
    }
    PclWindow changing;
    Time t=2000000;
    for(Time id=1;id<100;++id,t+=25000) {
        const int n=id%2?2:4;
        for(int k=0;k<n;++k) changing.add(t+k*25000/n,id);
    }
    assert(changing.select(t,120,FLT_MAX)==40);
    changing.add(t,1);
    assert(changing.select(t+10,120,FLT_MAX)==FLT_MAX);
    for(int i=1;i<=120;++i) changing.add(t+i*8000,1);
    assert(changing.select(t+1000000,120,FLT_MAX)==FLT_MAX);
    puts("PCL IDs: 1-6x, changing multiplier, ID reset, FG off, stuck IDs and stale data passed");
}

static void testWireFormat() {
    EVENT_RECORD event{};
    BYTE payload[9]{};
    event.UserData = payload;
    auto& header = event.EventHeader;
    header.ProviderId = provider;
    header.ProcessId = 23;
    header.EventDescriptor.Id = 1;
    for (BYTE version : {BYTE{0},BYTE{1}}) {
        header.EventDescriptor.Version = version;
        event.UserDataLength = version ? 9 : 5;
        for (int kind : {0,1,2,50,100,101,102,255}) {
            payload[4] = static_cast<BYTE>(kind);
            Kind expected = kind == 1 ? Kind::original : kind == 50 ? Kind::xefg :
                            kind == 101 ? Kind::fsr : Kind::ignored;
            assert(decode(event,23,provider)==expected);
            assert(decode(event,24,provider)==Kind::ignored);
        }
        payload[4] = 101;
        --event.UserDataLength;
        assert(decode(event,23,provider)==Kind::ignored);
    }
    event.UserDataLength = 9;
    header.EventDescriptor.Version = 2;
    assert(decode(event,23,provider)==Kind::ignored);
    header.EventDescriptor.Version = 1;
    header.EventDescriptor.Id = 2;
    assert(decode(event,23,provider)==Kind::ignored);
    header.EventDescriptor.Id = 1;
    header.ProviderId.Data1++;
    assert(decode(event,23,provider)==Kind::ignored);
    puts("Both event versions, PID, provider, unknown, repeated and malformed events passed");
}

static void testAppEvents() {
    EVENT_RECORD event{};
    DWORD payload = 77, frame = 0;
    event.UserData = &payload;
    event.UserDataLength = 4;
    auto& header = event.EventHeader;
    header.ProviderId = provider;
    header.ProcessId = 23;
    for (USHORT id = 1; id < 70; ++id) {
        header.EventDescriptor.Id = id;
        const AppEvent expected = id==52 ? AppEvent::simulation : id==56 ? AppEvent::present : AppEvent::none;
        frame = 0;
        assert(decodeApp(event,23,provider,frame)==expected);
        assert(frame==(expected==AppEvent::none ? 0u : 77u));
        assert(decodeApp(event,24,provider,frame)==AppEvent::none);
        assert(id==1 || decode(event,23,provider)==Kind::ignored);
    }
    header.EventDescriptor.Id = 52;
    event.UserDataLength = 3;
    assert(decodeApp(event,23,provider,frame)==AppEvent::none);
    event.UserDataLength = 4;
    header.ProviderId.Data1++;
    assert(decodeApp(event,23,provider,frame)==AppEvent::none);
    puts("XeLL application events, PID, provider and malformed events passed");
}

static void testMeter(Kind kind) {
    for (unsigned n : {2u,3u,4u,6u}) {
        Window w;
        Time t = 2000000;
        for (int i=0; i<120; ++i,t+=25000) {
            for (unsigned k=1;k<n;++k) w.add(t-25000+k*25000/n,kind);
            w.add(t,Kind::original);
        }
        assert(w.select(t,FLT_MAX)==40);
        assert(w.select(t,95)==40);
        assert(w.select(t+700000,FLT_MAX)==FLT_MAX);
        assert(w.select(t+700000,95)==95);
        w.add(t-50000,kind);
        for(int i=0;i<6;++i,t+=25000) w.add(t,Kind::original);
        assert(w.select(t,95)==FLT_MAX);
        assert(w.select(t+900000,FLT_MAX)==FLT_MAX);
        w.add(t+1000000,kind);
        assert(w.select(t+1000001,FLT_MAX)==FLT_MAX);
    }
    Window w;
    for(Time t=1000000; t<=7000000; t+=5000) {
        if (t%15000) w.add(t-1500,kind);
        w.add(t,Kind::original);
    }
    assert(w.select(7010000,FLT_MAX)==200);
    w.add(7010001,kind==Kind::xefg ? Kind::fsr : Kind::xefg);
    assert(w.select(7010002,FLT_MAX)==FLT_MAX);
    Window empty;
    for (Time t=1000000;t<=2000000;t+=20000) empty.add(t,Kind::original);
    assert(empty.select(2010000,FLT_MAX)==FLT_MAX);
    assert(empty.select(2010000,60)==60);
    Window missing;
    for(Time t=1000000;t<=2000000;t+=20000) missing.add(t,kind);
    assert(missing.select(2010000,FLT_MAX)==FLT_MAX);
    printf("%s original rate, 2-6x, variable generation, stale, missing and off passed\n",
           kind==Kind::xefg ? "XeFG" : "FSR");
}

// Starts a trace and ends without cleaning up, like a crashed Afterburner.
constexpr GUID crashId = {0x1049aed9,0x7317,0x45aa,{0xab,0x56,0x07,0xdd,0xfa,0x70,0x92,0x3b}};
constexpr auto crashName = L"BaseFPS-Test-Crash";
static int crash() {
    Session session;
    const ULONG error = session.update(GetCurrentProcessId(),crashId,crashName);
    TerminateProcess(GetCurrentProcess(),error ? error : 77);
    return 0;
}
static int recovers() {
    WCHAR command[MAX_PATH+16];
    GetModuleFileNameW(nullptr,command+1,MAX_PATH);
    command[0] = L'"';
    wcscat_s(command,L"\" --crash");
    STARTUPINFOW si{sizeof si};
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(nullptr,command,nullptr,nullptr,FALSE,0,nullptr,nullptr,&si,&pi)) return 1;
    WaitForSingleObject(pi.hProcess,10000);
    DWORD code = 0;
    GetExitCodeProcess(pi.hProcess,&code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    struct { EVENT_TRACE_PROPERTIES p; WCHAR name[128]; } query{};
    query.p.Wnode.BufferSize = sizeof query;
    query.p.LoggerNameOffset = offsetof(decltype(query),name);
    const ULONG left = ControlTraceW(0,crashName,&query.p,EVENT_TRACE_CONTROL_QUERY);
    Session first, second;
    const ULONG taken = first.update(GetCurrentProcessId(),crashId,crashName);
    const ULONG refused = second.update(GetCurrentProcessId(),crashId,crashName);
    const bool kept = first.running();
    first.stop();
    second.stop();
    printf("Crash recovery: child %lu, abandoned trace query %lu, recovered %lu, second owner refused %lu\n",code,left,taken,refused);
    return code==77 && !left && !taken && kept && refused==ERROR_ALREADY_EXISTS ? 0 : 1;
}

// Optional integration test. A separate GUID keeps test data away from
// PresentMon, Afterburner and games. No events are written to disk.
static int live() {
    const GUID testId = {0x1049aed9,0x7317,0x45aa,{0xab,0x56,0x07,0xdd,0xfa,0x70,0x92,0x3b}};
    constexpr auto name = L"BaseFPS-Test-FrameMarkers";
    REGHANDLE writer{};
    if (ULONG rc=EventRegister(&testId,nullptr,nullptr,&writer)) return static_cast<int>(rc);
    const DWORD pid = GetCurrentProcessId();
    int result = 0;
    for (BYTE version : {BYTE{0},BYTE{1}}) {
        Session session;
        ULONG error = session.update(pid,testId,name);
        if (error) {
            printf("Trace start failed, Windows error %lu\n",error);
            result = static_cast<int>(error);
            break;
        }
        EVENT_DESCRIPTOR desc{1,version,0,4,0,1,1};
        BYTE data[9]{};
        EVENT_DATA_DESCRIPTOR payload{};
        EventDataDescCreate(&payload,data,version ? 9 : 5);
        const Time start=now();
        Time first=0, last=0;
        DWORD count=0;
        FLOAT value=FLT_MAX;
        while (now()-start<2400000) {
            Time elapsed = now()-start;
            const bool original = count%2==1;
            if (original) {
                if (!first) first=elapsed;
                last=elapsed;
            }
            data[4]=original ? 1 : (version ? 101 : 50);
            memcpy(data,&count,sizeof(count));
            ++count;
            error = EventWrite(writer,&desc,1,&payload);
            if (error || (error=session.update(pid,testId,name))!=0) break;
            value=session.select(pid,FLT_MAX);
            assert(session.select(pid+1,91)==91);
            Sleep(10);
        }
        const double expected = last>first ? (count/2-1)*1000000.0/(last-first) : 0;
        printf("Live %s expected %.1f measured %.0f, error %lu\n",
               version ? "FSR" : "XeFG",expected,value==FLT_MAX ? -1.0 : value,error);
        if (error || expected<5 || std::abs(expected-value)>expected*0.15+1) result=1;
        for(int i=0;i<50;++i) {
            data[4]=1;
            EventWrite(writer,&desc,1,&payload);
            session.update(pid,testId,name);
            Sleep(12);
        }
        if (session.select(pid,FLT_MAX)!=FLT_MAX) result=2;
        session.stop();
        if (session.select(pid,88)!=88 || EventProviderEnabled(writer,4,1)) result=3;
    }
    if (!result) {
        Session session;
        ULONG error = session.update(pid,testId,name);
        EVENT_DESCRIPTOR desc{52,0,0,4,0,52,0x20};
        DWORD frame = 0;
        EVENT_DATA_DESCRIPTOR payload{};
        EventDataDescCreate(&payload,&frame,sizeof frame);
        const Time start = now();
        Time last = start;
        while (!error && now()-start<2000000) {
            ++frame;
            last = now();
            EventWrite(writer,&desc,1,&payload);
            error = session.update(pid,testId,name);
            Sleep(10);
        }
        const double expected = (frame-1)*1000000.0/(last-start), value = session.gameFps(pid);
        session.stop(); // Windows would keep the trace running after this test.
        printf("Live XeLL expected %.1f measured %.1f, error %lu\n",expected,value,error);
        if (error || std::abs(expected-value)>expected*0.15+1) result = 4;
    }
    EventUnregister(writer);
    return result;
}
int main(int argc,char** argv) {
    if (argc==2 && !strcmp(argv[1],"--crash")) return crash();
    testPcl();
    testWireFormat();
    testAppEvents();
    testMeter(Kind::xefg);
    testMeter(Kind::fsr);
    return argc==2 && !strcmp(argv[1],"--live") ? (recovers() ? 9 : live()) : 0;
}

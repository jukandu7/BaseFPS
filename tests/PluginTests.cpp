#include "../src/BaseFPS.cpp"
#include <cassert>
#include <cstdio>
DWORD stamp = 100;
API DWORD GetTimestamp(){ return stamp; }
int main(){
    static_assert(sizeof(Entry)==12416);
    static_assert(offsetof(Entry,dwGpuFrameTime)==9340);
    for(DWORD interval : {500u,100u,1000u,500u}){
        stamp+=interval;
        GetSourceData(0);
        assert(lastStamp==stamp);
        cached=999;
        assert(GetSourceData(0)==999);
        stamp+=interval;
        assert(GetSourceData(0)!=999);
    }
    Uninit();
    assert(!worker && lastStamp==0 && cached==FLT_MAX);
    puts("Afterburner poll timestamps and unload OK");
    for(int n=1;n<=6;n++){
        Detector d;
        FLOAT value=0;
        for(Tick t=1000;t<=4000;t+=25){
            Reading r{42,t*1000,25000,40.0*n};
            d.sample(t,r);
            if(t%500==0) value=d.poll(t,r);
        }
        assert(value==(n==1?FLT_MAX:40));
        assert(d.poll(4500,{42,4000000,25000,40.0*n})==FLT_MAX);
        printf("%dx and stale data passed\n",n);
    }
    Detector d;
    for(Tick t=1000;t<3000;t+=32) d.poll(t,{15,t*1000,15358,195.7});
    assert(d.poll(3000,{15,3000000,15358,195.7})==65);
    assert(d.poll(3010,{15,3010000,15358,65})==FLT_MAX);
    for(Tick t=3100;t<5500;t+=32) d.poll(t,{15,t*1000,15358,195.7});
    assert(d.visible);
    assert(d.poll(5500,{16,5500000,15358,195.7})==FLT_MAX && d.count==1);
    for(Tick t=5600;t<8500;t+=32) assert(d.poll(t,{16,t*1000,0,200})==FLT_MAX);
    assert(d.poll(9000,{})==FLT_MAX && !d.pid);
    puts("Frame generation off, process switch and missing timing checks passed");
    static Memory mem{};
    mem.dwSignature=0x52545353;
    mem.dwVersion=0x20015;
    mem.dwAppArrOffset=offsetof(Memory,arrApp);
    mem.dwAppEntrySize=sizeof(Entry);
    mem.dwAppArrSize=1;
    mem.dwLastForegroundAppProcessID=9;
    auto& entry=mem.arrApp[0];
    entry.dwProcessID=9;entry.dwTime1=1000;
    entry.dwStatFrameTimeBufFramerate=1957;
    entry.qwGpuRenderEndTime=1000000;entry.dwGpuFrameTime=15358;
    assert(snapshot(&mem,sizeof mem,1100).total==195.7);
    entry.qwGpuRenderEndTime=0;entry.dwGpuFrameTime=0;
    entry.dwStatFrameTimeBufFramerate=0;
    const auto noReflex=snapshot(&mem,sizeof mem,1100);
    assert(noReflex.pid==9 && !noReflex.frameUs && !noReflex.renderEnd);
    markers::Window markersOnly;
    for(Tick t=1000000;t<=2000000;t+=20000) {
        markersOnly.add(t-10000,markers::Kind::fsr);
        markersOnly.add(t,markers::Kind::original);
    }
    assert(markersOnly.select(2000000,d.poll(9100,noReflex))==50);
    puts("RTSS foreground with no Reflex timestamps or FPS estimate passed");
    assert(!snapshot(&mem,sizeof mem,3000).pid);
    assert(!snapshot(&mem,100,1100).pid);
    mem.dwLastForegroundAppProcessID=10;
    assert(!snapshot(&mem,sizeof mem,1100).pid);
    puts("RTSS entry checks passed");
}

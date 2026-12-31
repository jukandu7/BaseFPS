// Runs the plugin logic against whatever game RTSS reports. Read-only, not part
// of build.cmd because it needs a running game. Usage: LiveTests.exe [seconds]
#include "../src/BaseFPS.cpp"
#include <cstdio>
#include <cstdlib>
API DWORD GetTimestamp() { return 0; }
int main(int argc,char** argv) {
    const int seconds=argc>1 ? atoi(argv[1]) : 15;
    GetSourceData(0);
    FILETIME a,b,k0,u0,k1,u1;
    for(int i=0;i<seconds*2;++i) {
        GetThreadTimes(worker,&a,&b,&k0,&u0);
        Sleep(500);
        GetThreadTimes(worker,&a,&b,&k1,&u1);
        const FLOAT base=GetSourceData(0), ratio=cachedRatio, quality=cachedQuality;
        const Reading r=readRTSS();
        Guard guard(samples);
        const auto t=markers::now();
        size_t dirty=0;
        for(size_t n=0;n<frameClock.count;++n)
            dirty+=!frameClock.steps[(frameClock.head+n)%frameClock.steps.size()].clean;
        printf("pid %lu total %.1f counted %.1f skipped %zu/%zu pcl %.1f old-estimate %.1f | base %.0f x%.2f quality %.0f | cpu %.1f%%\n",
               r.pid,r.total,frameClock.fps(t),dirty,frameClock.count,frames.gameFps(r.pid),
               detector.renderFps(GetTickCount64()),base==FLT_MAX?-1.0:base,ratio==FLT_MAX?-1.0:ratio,
               quality==FLT_MAX?0.0:quality,
               ((k1.dwLowDateTime-k0.dwLowDateTime)+(u1.dwLowDateTime-u0.dwLowDateTime))/50000.0);
        fflush(stdout);
    }
    Uninit();
}

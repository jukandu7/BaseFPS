#include "../src/BaseFPS.cpp"
#include <cassert>
#include <cstdio>
#include <initializer_list>

// Replay a game at a given rendered rate through a poller with a given period.
// Every stallEvery-th poll is late, as when the CPU is saturated.
static double replay(FrameClock& c, Tick& t, DWORD pid, double fps, Tick period,
                     unsigned stallEvery=0, Tick stall=0, Tick duration=2000000) {
    const Tick start=t;
    const Tick origin=c.pid==pid ? c.lastSim+Tick(1000000/fps) : 5000000;
    unsigned n=0;
    while(t-start<duration) {
        t+=stallEvery && ++n%stallEvery==0 ? stall : period;
        c.poll(t,pid,origin+Tick(Tick((t-start)*fps/1000000)*1000000/fps));
    }
    return c.fps(t);
}
static bool close(double a,double b,double tolerance=0.02) { return std::abs(a-b)<=b*tolerance; }

int main() {
    DWORD pid=100;
    Tick t=1000000;
    for(double fps : {24.0,40.0,60.0,97.0,143.0,200.0}) {
        FrameClock c;
        const double base=replay(c,t,++pid,fps,1000);
        assert(close(base,fps));
        // Late polls hide frames. They must not bias the count.
        FrameClock busy;
        const double stalled=replay(busy,t,++pid,fps,1000,40,9000);
        printf("%.0f FPS: steady %.1f, with stalls %.1f\n",fps,base,stalled);
        assert(close(stalled,fps,0.05));
        for(unsigned multiplier=1; multiplier<=6; ++multiplier) {
            FrameGenGate g;
            assert(!g.update(1000,fps*multiplier,base));
            assert(g.update(1700,fps*multiplier,base)==(multiplier>1));
        }
    }
    puts("Counted frames: 24-200 FPS, late polls and 1-6x passed");
    // Polling too slowly to see every frame gives no value instead of a wrong one.
    FrameClock slow;
    assert(replay(slow,t,++pid,143,15600)==0);
    // FG off at very high FPS must stay hidden even if some frames are missed.
    for(double fps : {300.0,400.0,500.0}) {
        FrameClock c;
        const double seen=replay(c,t,++pid,fps,1100);
        FrameGenGate g;
        g.update(1000,fps,seen);
        assert(!g.update(2000,fps,seen));
    }
    puts("Slow polling and high FPS without FG passed");
    FrameClock c;
    replay(c,t,++pid,120,1000);
    assert(close(replay(c,t,pid,60,1000),60));     // Rendered rate changes.
    assert(c.fps(t+400000)==0 && !c.active(t+600000)); // Stale.
    c.poll(t+=1000,pid,c.lastSim+400000);          // Loading screen.
    assert(c.fps(t)==0);
    replay(c,t,pid,60,1000);
    c.poll(t+=1000,pid+1,9000000);                 // Another process.
    assert(c.fps(t)==0 && c.count==0);
    c.poll(t+=1000,pid+1,0);                       // No Reflex data (other vendors).
    assert(!c.active(t) && c.fps(t)==0);
    FrameGenGate g;
    g.update(1000,200,100); assert(g.update(1700,200,100));
    assert(!g.update(1800,100,100));
    puts("Rate change, stale data, pause, process switch, no Reflex and FG off passed");
    // Counts beat estimates, and a count without a gap overrides an estimate.
    assert(choose(50,143,true,170).base==50);
    assert(choose(-1,142.8,true,170).base==143 && choose(-1,142.8,true,170).quality==Quality::measured);
    assert(choose(-1,142.8,false,70).base==FLT_MAX);
    assert(choose(-1,0,false,70).base==70 && choose(-1,0,false,70).quality==Quality::estimated);
    assert(choose(-1,0,false,FLT_MAX).quality==Quality::none);
    assert(choose(FLT_MAX,143,true,70).base==FLT_MAX);
    puts("Measured and estimated source selection passed");
    markers::GameWindow game;
    for(markers::Time i=0;i<180;++i) {
        game.add(1000000+i*16667,i+10);
        game.add(1000500+i*16667,i+10);
    }
    const markers::Time end=1000000+179*16667;
    assert(close(game.fps(end+1000),60) && game.fps(end+500000)==0);
    puts("Game present markers passed");
}

#pragma once
#include <windows.h>
#include <array>
#include <cstddef>

// Counts real frames from the simulation-start timestamp RTSS republishes for
// each Reflex report. Generated frames do not run a simulation, so the value
// advances once per rendered frame with DLSS, FSR or XeSS frame generation.
// Only the newest report is visible, so a late poll can hide a frame. Intervals
// with a poll gap long enough for that are left out of count and elapsed time.
struct FrameClock {
    using Micros = ULONGLONG;
    struct Step { Micros at; DWORD us; bool clean; };
    static constexpr Micros maxPollGap = 3000;
    std::array<Step, 1024> steps{};
    size_t head = 0, count = 0;
    DWORD pid = 0;
    Micros lastPoll = 0, lastChange = 0, lastSim = 0;
    Micros worstGap = 0; // Longest poll gap within the current interval.

    void poll(Micros now, DWORD process, Micros sim) {
        if (process != pid || !process || !sim || sim < lastSim) {
            *this = {};
            pid = process;
        }
        if (!pid || !sim) return;
        if (lastPoll && now - lastPoll > worstGap) worstGap = now - lastPoll;
        lastPoll = now;
        if (sim == lastSim) return;
        if (lastSim) {
            const Micros d = sim - lastSim;
            if (d > 250000) head = count = 0; // Pause or loading screen.
            else {
                if (count == steps.size()) drop();
                const bool clean = worstGap <= maxPollGap || worstGap * 4 <= d;
                steps[(head + count++) % steps.size()] = {now, static_cast<DWORD>(d), clean};
            }
        }
        lastSim = sim;
        lastChange = now;
        worstGap = 0;
        while (count && now - steps[head].at > 1000000) drop();
    }

    // True while timestamps advance and fast polling is worthwhile.
    bool active(Micros now) const {
        return lastChange && now >= lastChange && now - lastChange < 500000;
    }

    // Measured rendered FPS, or 0 without enough trustworthy intervals.
    double fps(Micros now) const {
        if (!lastChange || now < lastChange || now - lastChange > 350000) return 0;
        size_t good = 0;
        Micros sum = 0;
        for (size_t i = 0; i < count; ++i) {
            const Step& s = steps[(head + i) % steps.size()];
            if (s.clean && now - s.at <= 1000000) { ++good; sum += s.us; }
        }
        if (good < 5 || good * 4 < count || sum < 400000) return 0;
        return good * 1000000.0 / sum;
    }

private:
    void drop() { head = (head + 1) % steps.size(); --count; }
};

// Decides whether frame generation is on from a sustained gap between total
// and rendered FPS. The multiplier is an output, never an assumption.
struct FrameGenGate {
    ULONGLONG since = 0;
    bool visible = false;
    bool update(ULONGLONG nowMs, double total, double base) {
        const double ratio = base > 0 ? total / base : 0;
        if (base < 5 || ratio < (visible ? 1.45 : 1.65) || ratio > 6.6) {
            since = 0;
            return visible = false;
        }
        if (!since) since = nowMs;
        return visible = visible || nowMs - since >= 650;
    }
};

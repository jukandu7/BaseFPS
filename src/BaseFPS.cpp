// Base FPS for MSI Afterburner 4.6.6 and RTSS 7.3.7.
// Build in an x86 Visual Studio Developer Prompt:
// cl /std:c++17 /LD /MT /EHsc /O2 /I"C:\Program Files (x86)\MSI Afterburner\SDK\Include" /I"C:\Program Files (x86)\RivaTuner Statistics Server\SDK\Include" BaseFPS.cpp
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <process.h>
#include <MSIAfterburnerMonitoringSourceDesc.h>
#include <MSIAfterburnerExports.h>
#include <RTSSSharedMemory.h>
#include <algorithm>
#include <array>
#include <cfloat>
#include <cmath>
#include <cstddef>
#include <cstring>
#include "FrameClock.h"
#include "FrameMarkers.h"

namespace {
using Memory = RTSS_SHARED_MEMORY;
using Entry = Memory::RTSS_SHARED_MEMORY_APP_ENTRY;
using Tick = ULONGLONG;
constexpr DWORD sourceId = 0xB5E; // Stable ID for per-sensor OSD formatting.
constexpr DWORD ratioId = 0xB5F, qualityId = 0xB60; // Optional, off by default.

// Setup stores only display preferences next to the DLL. A manual DLL-only
// install retains the original BASE suffix for existing overlays.
bool standaloneLabel() {
    HMODULE self = nullptr;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                            GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                            reinterpret_cast<LPCWSTR>(&sourceId), &self)) return false;
    wchar_t path[MAX_PATH] = {};
    DWORD length = GetModuleFileNameW(self, path, MAX_PATH);
    if (length < 5 || length >= MAX_PATH) return false;
    wcscpy_s(path + length - 4, 5, L".cfg");
    wchar_t placement[32] = {};
    GetPrivateProfileStringW(L"Display", L"Effective", L"Automatic",
                             placement, 32, path);
    return _wcsicmp(placement, L"Standalone") == 0;
}

struct Reading {
    DWORD pid = 0;
    Tick renderEnd = 0;
    DWORD frameUs = 0;
    double total = 0;
    Tick simStart = 0; // Microseconds, one new value per rendered frame.
};

// Read only the foreground RTSS entry's timing counters. The process ID
// separates sample histories when switching applications.
Reading snapshot(const Memory* m, size_t bytes, DWORD now) {
    if (!m || bytes < 96 || m->dwSignature != 0x52545353 ||
        m->dwVersion < 0x20015 || m->dwVersion >= 0x30000) return {};
    const size_t start = m->dwAppArrOffset, stride = m->dwAppEntrySize;
    const DWORD index = m->dwLastForegroundApp, count = m->dwAppArrSize;
    if (start < 96 || start >= bytes || start % 8 || stride % 8 ||
        stride < offsetof(Entry, dwGpuFrameTime) + sizeof(DWORD) ||
        index >= count || count > (bytes - start) / stride) return {};
    const auto* app = reinterpret_cast<const volatile Entry*>(
        reinterpret_cast<const BYTE*>(m) + start + index * stride);
    const DWORD pid = app->dwProcessID, end = app->dwTime1;
    if (!pid || !end || now - end >= 1700 || pid != m->dwLastForegroundAppProcessID)
        return {};
    Reading r{pid, app->qwGpuRenderEndTime, app->dwGpuFrameTime,
              app->dwStatFrameTimeBufFramerate / 10.0, app->qwSimStartTime};
    if (app->dwProcessID != pid || app->qwGpuRenderEndTime != r.renderEnd ||
        app->qwSimStartTime != r.simStart ||
        m->dwLastForegroundApp != index || m->dwLastForegroundAppProcessID != pid)
        return {};
    return r;
}

// Kept mapped between fast polls and reopened every second, so a restarted
// RTSS is picked up.
class SharedMemory {
    HANDLE file = nullptr;
    const Memory* m = nullptr;
    size_t bytes = 0;
    Tick opened = 0;
public:
    SharedMemory() = default;
    SharedMemory(const SharedMemory&) = delete;
    ~SharedMemory() { close(); }
    void close() {
        if (m) UnmapViewOfFile(m);
        if (file) CloseHandle(file);
        m = nullptr;
        file = nullptr;
    }
    Reading read() {
        const Tick now = GetTickCount64();
        if (!m || now - opened > 1000) {
            close();
            file = OpenFileMappingW(FILE_MAP_READ, FALSE, L"RTSSSharedMemoryV2");
            if (!file) return {};
            m = static_cast<const Memory*>(MapViewOfFile(file, FILE_MAP_READ, 0, 0, 0));
            MEMORY_BASIC_INFORMATION info{};
            if (!m || !VirtualQuery(m, &info, sizeof info)) { close(); return {}; }
            bytes = info.RegionSize;
            opened = now;
        }
        return snapshot(m, bytes, GetTickCount());
    }
};

Reading readRTSS() { return SharedMemory().read(); }

struct Detector {
    struct Sample { Tick at; DWORD us; };
    std::array<Sample, 64> history{};
    size_t count = 0;
    DWORD pid = 0;
    Tick lastEnd = 0, lastChange = 0, since = 0;
    bool visible = false;

    void sample(Tick now, const Reading& r) {
        if (pid != r.pid || !r.pid || (lastEnd && (r.renderEnd < lastEnd ||
            now - lastChange > 450))) {
            count = 0;
            since = lastEnd = lastChange = 0;
            visible = false;
            pid = r.pid;
        }
        if (!pid) return;
        size_t expired = 0;
        while (expired < count && now - history[expired].at > 1000) ++expired;
        if (expired) {
            for (size_t i = expired; i < count; ++i) history[i - expired] = history[i];
            count -= expired;
        }
        if (!r.renderEnd || r.renderEnd == lastEnd) return;
        lastEnd = r.renderEnd;
        if (r.frameUs < 700 || r.frameUs > 200000) return;
        lastChange = now;
        if (count == history.size()) {
            for (size_t i = 1; i < count; ++i) history[i-1] = history[i];
            --count;
        }
        history[count++] = {now, r.frameUs};
    }

    // Trim the fastest and slowest tenth of the last second of Reflex samples.
    double renderFps(Tick now) const {
        if (count < 5 || now - lastChange > 350 || now - history[0].at < 500)
            return 0;
        std::array<DWORD, 64> sorted{};
        for (size_t i = 0; i < count; ++i) sorted[i] = history[i].us;
        std::sort(sorted.begin(), sorted.begin() + count);
        const size_t trim = count / 10;
        DWORD sum = 0;
        for (size_t i = trim; i < count - trim; ++i) sum += sorted[i];
        return 1000000.0 * (count - 2 * trim) / sum;
    }

    // Infer frame generation from a sustained separation. No fixed multiplier.
    FLOAT poll(Tick now, const Reading& r) {
        sample(now, r);
        const double base = renderFps(now);
        const double ratio = base > 0 ? r.total / base : 0;
        if (base < 5 || ratio < (visible ? 1.45 : 1.65) || ratio > 6.6) {
            since = 0;
            visible = false;
            return FLT_MAX;
        }
        if (!since) since = now;
        if (now - since < 650) return FLT_MAX;
        visible = true;
        return static_cast<FLOAT>(std::round(base));
    }
};

struct Guard {
    SRWLOCK& lock;
    explicit Guard(SRWLOCK& l) : lock(l) { AcquireSRWLockExclusive(&lock); }
    ~Guard() { ReleaseSRWLockExclusive(&lock); }
    Guard(const Guard&) = delete;
};
enum class Quality { none = 0, estimated = 1, measured = 2 };
struct Result {
    FLOAT base = FLT_MAX;
    Quality quality = Quality::none;
};

// Direct frame counts come first. The GPU-time estimate is only used when
// nothing counted real frames; a count that shows no gap means FG is off.
Result choose(FLOAT marked, double counted, bool generating, FLOAT estimate) {
    if (marked >= 0) return {marked, marked == FLT_MAX ? Quality::none : Quality::measured};
    if (counted > 0) {
        if (!generating) return {};
        return {static_cast<FLOAT>(std::round(counted)), Quality::measured};
    }
    return {estimate, estimate == FLT_MAX ? Quality::none : Quality::estimated};
}

SRWLOCK lifecycle = SRWLOCK_INIT, samples = SRWLOCK_INIT;
HANDLE stopEvent = nullptr, worker = nullptr;
Detector detector;
FrameClock frameClock;
FrameGenGate gate;
markers::Session frames;
DWORD lastStamp = 0;
FLOAT cached = FLT_MAX, cachedRatio = FLT_MAX, cachedQuality = FLT_MAX;

// Collect individual timings between hardware polls without changing the OSD.
// Polls every millisecond only while RTSS publishes per-frame timestamps.
unsigned __stdcall monitor(void*) {
    HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr,
        CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_ABOVE_NORMAL);
    SharedMemory shared;
    Tick nextSlow = 0;
    DWORD delay = 0;
    for (;;) {
        DWORD wait;
        LARGE_INTEGER due;
        due.QuadPart = -10000;
        if (delay == 1 && timer && SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE)) {
            const HANDLE handles[] = {stopEvent, timer};
            wait = WaitForMultipleObjects(2, handles, FALSE, INFINITE);
            if (wait == WAIT_OBJECT_0 + 1) wait = WAIT_TIMEOUT;
        } else wait = WaitForSingleObject(stopEvent, delay == 1 ? 32 : delay);
        if (wait != WAIT_TIMEOUT) break;
        const Tick ms = GetTickCount64(), us = markers::now();
        const bool slow = ms >= nextSlow;
        Reading r;
        bool fast;
        {
            Guard guard(samples);
            r = shared.read();
            frameClock.poll(us, r.pid, r.simStart);
            fast = frameClock.active(us);
            if (slow) detector.sample(ms, r);
        }
        if (slow) {
            frames.update(r.pid);
            nextSlow = ms + (r.pid ? 32 : 500);
        }
        delay = fast ? 1 : r.pid ? 32 : 500;
    }
    if (timer) CloseHandle(timer);
    frames.stop();
    return 0;
}

// Caller holds samples.
Result evaluate(const Reading& r) {
    const Tick ms = GetTickCount64();
    const FLOAT estimate = detector.poll(ms, r);
    double counted = r.pid && r.pid == frameClock.pid ? frameClock.fps(markers::now()) : 0;
    if (counted <= 0) counted = frames.gameFps(r.pid);
    const bool generating = gate.update(ms, r.total, counted);
    return choose(frames.select(r.pid, -1.0f, r.total), counted, generating, estimate);
}
} // namespace

#define API extern "C" __declspec(dllexport)
API DWORD GetSourcesNum() { return 3; }

API BOOL GetSourceDesc(DWORD index, LPMONITORING_SOURCE_DESC d) {
    if (index > 2 || !d || d->dwVersion < 0x10000) return FALSE;
    static const char* const names[] = {"Base FPS", "Frame gen multiplier", "Base FPS quality"};
    static const char* const formats[] = {"%.0f", "%.1f", "%.0f"};
    static const DWORD ids[] = {sourceId, ratioId, qualityId};
    static const FLOAT limits[] = {300.0f, 6.0f, 2.0f};
    strcpy_s(d->szName, names[index]);
    strcpy_s(d->szGroup, "FPS");
    strcpy_s(d->szUnits, index == 0 ? (standaloneLabel() ? "FPS" : "BASE") : index == 1 ? "x" : "");
    strcpy_s(d->szFormat, formats[index]);
    d->szNameTemplate[0] = d->szGroupTemplate[0] = 0;
    d->dwID = ids[index];
    d->dwInstance = 0xffffffff;
    d->fltMaxLimit = limits[index];
    d->fltMinLimit = 0.0f;
    return TRUE;
}

API FLOAT GetSourceData(DWORD index) {
    if (index > 2) return FLT_MAX;
    const auto value = [index] { return index == 0 ? cached : index == 1 ? cachedRatio : cachedQuality; };
    Guard guard(lifecycle);
    if (!worker) {
        stopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!stopEvent) return FLT_MAX;
        worker = reinterpret_cast<HANDLE>(_beginthreadex(nullptr, 0, monitor, nullptr, 0, nullptr));
        if (!worker) {
            CloseHandle(stopEvent);
            stopEvent = nullptr;
            return FLT_MAX;
        }
    }
    static const auto timestamp = reinterpret_cast<GET_TIMESTAMP_PROC>(
        GetProcAddress(GetModuleHandleW(nullptr), "GetTimestamp"));
    const DWORD stamp = timestamp ? timestamp() : 0;
    if (stamp && stamp == lastStamp) return value();
    Guard data(samples);
    const Reading r = readRTSS();
    const Result result = evaluate(r);
    const bool shown = result.base != FLT_MAX;
    cached = result.base;
    cachedRatio = shown && result.base > 0 && r.total > 0 ? static_cast<FLOAT>(r.total / result.base) : FLT_MAX;
    cachedQuality = shown ? static_cast<FLOAT>(result.quality) : FLT_MAX;
    lastStamp = stamp;
    return value();
}

API void Uninit() {
    Guard guard(lifecycle);
    if (worker) {
        SetEvent(stopEvent);
        WaitForSingleObject(worker, INFINITE);
        CloseHandle(worker);
        CloseHandle(stopEvent);
        worker = stopEvent = nullptr;
    }
    detector = {};
    frameClock = {};
    gate = {};
    lastStamp = 0;
    cached = cachedRatio = cachedQuality = FLT_MAX;
}

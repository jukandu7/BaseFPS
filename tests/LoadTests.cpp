#include <windows.h>
#include <MSIAfterburnerMonitoringSourceDesc.h>
#include <cassert>
#include <cstdio>
#include <cfloat>
#include <cstring>
#include <initializer_list>

// Exercise the compiled DLL from a private test directory, never the installed copy.
int main() {
    wchar_t path[MAX_PATH]{};
    swprintf_s(path, L"out\\load-%lu", GetCurrentProcessId());
    assert(CreateDirectoryW(path, nullptr));
    wchar_t dll[MAX_PATH]{}, cfg[MAX_PATH]{};
    swprintf_s(dll, L"%ls\\BaseFPS.dll", path);
    swprintf_s(cfg, L"%ls\\BaseFPS.cfg", path);
    assert(CopyFileW(L"out\\BaseFPS.dll", dll, TRUE));
    for (const char* mode : {"", "Standalone", "Automatic", "Custom"}) {
        if (mode[0]) {
            FILE* settings=nullptr;
            assert(_wfopen_s(&settings, cfg, L"wb") == 0);
            fprintf(settings, "[Display]\r\nEffective=%s\r\n",mode);
            fclose(settings);
        }
        auto h=LoadLibraryW(dll);
        assert(h);
        auto count=(DWORD(*)())GetProcAddress(h,"GetSourcesNum");
        auto desc=(BOOL(*)(DWORD,LPMONITORING_SOURCE_DESC))GetProcAddress(h,"GetSourceDesc");
        auto poll=(FLOAT(*)(DWORD))GetProcAddress(h,"GetSourceData");
        auto uninit=(void(*)())GetProcAddress(h,"Uninit");
        assert(count && desc && poll && uninit && count()==3);
        MONITORING_SOURCE_DESC d{};
        d.dwVersion=0x10000;
        assert(desc(0,&d) && !desc(3,&d) && d.dwVersion==0x10000);
        assert(!strcmp(d.szName,"Base FPS") && d.dwID==0xB5E);
        assert(!strcmp(d.szUnits,strcmp(mode,"Standalone")==0 ? "FPS" : "BASE"));
        assert(poll(3)==FLT_MAX);
        MONITORING_SOURCE_DESC extra{};
        extra.dwVersion=0x10000;
        assert(desc(1,&extra) && extra.dwID==0xB5F && !strcmp(extra.szName,"Frame gen multiplier"));
        assert(desc(2,&extra) && extra.dwID==0xB60 && !strcmp(extra.szName,"Base FPS quality"));
        poll(0);
        Sleep(50);
        printf("Loaded %s, suffix %s\n", mode[0] ? mode : "DLL only", d.szUnits);
        uninit();
        uninit();
        assert(FreeLibrary(h));
    }
    assert(DeleteFileW(cfg));
    assert(DeleteFileW(dll));
    assert(RemoveDirectoryW(path));
}

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <mmsystem.h>
#include <wchar.h>

typedef MCIERROR (WINAPI *mci_command)(MCIDEVICEID, UINT, DWORD_PTR, DWORD_PTR);
static HMODULE system_winmm(void) {
    HMODULE h=GetModuleHandleW(L"winmm.dll");
    if(h)return h;
    return LoadLibraryExW(L"winmm.dll",NULL,LOAD_LIBRARY_SEARCH_SYSTEM32);
}
static int media_relname(const WCHAR *s) {
    if(!s || lstrlenW(s)<9 || lstrlenW(s)>17)return 0;
    const WCHAR *slash=wcschr(s,L'\\');
    if(!slash)return 0;
    int n=(int)(slash-s);
    if(!((n==3 && CompareStringOrdinal(s,3,L"BGM",3,TRUE)==CSTR_EQUAL)
       ||(n==5 && CompareStringOrdinal(s,5,L"VOICE",5,TRUE)==CSTR_EQUAL)))return 0;
    const WCHAR *base=slash+1;
    const WCHAR *dot=wcschr(base,L'.');
    if(!dot || CompareStringOrdinal(dot,-1,L".wav",-1,TRUE)!=CSTR_EQUAL)return 0;
    if(dot-base<3 || dot-base>6)return 0;
    for(const WCHAR *x=base;x<dot;++x) {
      WCHAR ch=*x;
      if(!((ch>=L'0'&&ch<=L'9')||(ch>=L'A'&&ch<=L'Z')||(ch>=L'a'&&ch<=L'z')))return 0;
    }
    return 1;
}
static DWORD own_dll_path(WCHAR *path,DWORD cap) {
    HMODULE h=NULL;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCWSTR)&own_dll_path, &h))
        return 0;
    return GetModuleFileNameW(h,path,cap);
}
static BOOL midi_track(const WCHAR *relative) {
    if (lstrlenW(relative)!=11 || CompareStringOrdinal(relative,5,L"BGM\\G",5,TRUE)!=CSTR_EQUAL)
        return FALSE;
    WCHAR a=relative[5], b=relative[6];
    if(a<L'0'||a>L'9'||b<L'0'||b>L'9')return FALSE;
    int n=(a-L'0')*10+(b-L'0');
    return n>=1 && n<=31;
}
static int regular_file(const WCHAR *path) {
    DWORD attr=GetFileAttributesW(path);
    return attr!=INVALID_FILE_ATTRIBUTES && !(attr & FILE_ATTRIBUTE_DIRECTORY);
}
static int form_absolute(const WCHAR *relative,WCHAR *full,DWORD cap) {
    DWORD n=own_dll_path(full,cap);
    if(!n || n>=cap-1)return 0;
    WCHAR *slash=wcsrchr(full,L'\\');if(!slash)return 0;
    *slash=L'\0';
    slash=wcsrchr(full,L'\\');if(!slash)return 0;
    if(CompareStringOrdinal(slash+1,-1,L".winevdm",-1,TRUE)!=CSTR_EQUAL &&
       CompareStringOrdinal(slash+1,-1,L".winevdm-large",-1,TRUE)!=CSTR_EQUAL)return 0;
    WCHAR *tail=slash+1;
    DWORD avail=cap-(DWORD)(tail-full);
    if(midi_track(relative) && avail>64) {
        WCHAR mode[16];
        lstrcpyW(tail,L"PM2-MidiAudio.ini");
        GetPrivateProfileStringW(L"Audio",L"Mode",L"PCM",mode,16,full);
        if(CompareStringOrdinal(mode,-1,L"MIDI",-1,TRUE)==CSTR_EQUAL) {
            wsprintfW(tail,L"BgmProfiles\\A\\G%c%c.mp3",relative[5],relative[6]);
            if(regular_file(full))return 2;
            MessageBoxW(NULL,L"MIDI A MP3 missing. Using original PCM.",L"PM2",MB_OK|MB_ICONWARNING);
        }
    }
    if(lstrlenW(relative)+1>=avail)return 0;
    lstrcpyW(tail,relative);
    return regular_file(full);
}
static void trace_if_requested(const WCHAR *action,MCIDEVICEID id,const WCHAR *full,MCIERROR result) {
    WCHAR flag[3];
    if(GetEnvironmentVariableW(L"PMC2_AUDIO_TRACE",flag,3)!=1 || flag[0]!=L'1')return;
    WCHAR dest[1024], line[2048];
    DWORD n=own_dll_path(dest,1024);
    if(!n||n>=1000)return;
    WCHAR *end=wcsrchr(dest,L'\\');if(!end)return;
    lstrcpyW(end+1,L"pmc2-audio-qa.log");
    HANDLE f=CreateFileW(dest,FILE_APPEND_DATA,FILE_SHARE_READ|FILE_SHARE_WRITE,NULL,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,NULL);
    if(f==INVALID_HANDLE_VALUE)return;
    wsprintfW(line,L"%s device=%u result=%u path=%s\r\n",action,(unsigned)id,(unsigned)result,full);
    DWORD wrote;WriteFile(f,line,lstrlenW(line)*sizeof(WCHAR),&wrote,NULL);CloseHandle(f);
}
MCIERROR WINAPI Pm2MciSendCommandW(MCIDEVICEID id,UINT msg,DWORD_PTR flags,DWORD_PTR data) {
    HMODULE h=system_winmm();
    mci_command send=h ? (mci_command)GetProcAddress(h,"mciSendCommandW") : NULL;
    if(!send)return MCIERR_CANNOT_LOAD_DRIVER;
    if(msg==MCI_PLAY || msg==MCI_STOP || msg==MCI_CLOSE) {
        MCIERROR result=send(id,msg,flags,data);
        trace_if_requested(msg==MCI_PLAY?L"PLAY":msg==MCI_STOP?L"STOP":L"CLOSE",id,L"",result);
        return result;
    }
    if(msg!=MCI_OPEN || !data || (flags & 0xffff0000u) || !(flags&MCI_OPEN_ELEMENT)|| (flags&MCI_OPEN_ELEMENT_ID))
        return send(id,msg,flags,data);
    MCI_OPEN_PARMSW *caller=(MCI_OPEN_PARMSW*)data;
    if((flags&(MCI_OPEN_TYPE|MCI_OPEN_TYPE_ID))!=MCI_OPEN_TYPE || !caller->lpstrDeviceType ||
       CompareStringOrdinal(caller->lpstrDeviceType,-1,L"waveaudio",-1,TRUE)!=CSTR_EQUAL ||
       !media_relname(caller->lpstrElementName))return send(id,msg,flags,data);
    WCHAR full[1024];
    int media=form_absolute(caller->lpstrElementName,full,1024);
    if(!media)
        return send(id,msg,flags,data);
    MCI_OPEN_PARMSW local=*caller;
    local.lpstrElementName=full;
    if(media==2)local.lpstrDeviceType=L"mpegvideo";
    MCIERROR e=send(id,msg,flags,(DWORD_PTR)&local);
    trace_if_requested(L"OPEN",local.wDeviceID,full,e);
    if(media==2 && e) {
        WCHAR *dir=wcsrchr(full,L'\\');
        if(!dir)return e;
        *dir=0;
        dir=wcsrchr(full,L'\\'); if(!dir)return e;
        *dir=0;
        dir=wcsrchr(full,L'\\'); if(!dir)return e;
        lstrcpyW(dir+1,caller->lpstrElementName);
        MessageBoxW(NULL,L"Cannot open MIDI A MP3. Using original PCM.",L"PM2",MB_OK|MB_ICONWARNING);
        local=*caller;
        local.lpstrElementName=full;
        e=send(id,msg,flags,(DWORD_PTR)&local);
        trace_if_requested(L"OPEN",local.wDeviceID,full,e);
    }
    caller->wDeviceID=local.wDeviceID;
    return e;
}

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
static INIT_ONCE once=INIT_ONCE_STATIC_INIT;
static HFONT baseline;
static BOOL CALLBACK make_font(PINIT_ONCE unused,PVOID param,PVOID *ctx) {
 LOGFONTA f={0};
 if(GetObjectA(GetStockObject(SYSTEM_FONT),sizeof(f),&f)!=sizeof(f))return TRUE;
 f.lfHeight=16;f.lfWidth=7;
 baseline=CreateFontIndirectA(&f);
 return TRUE;
}
BOOL WINAPI PmcText(HDC h,int x,int y,LPCSTR s,int count) {
 if(!h||!s||count<1||GetObjectType(h)!=OBJ_MEMDC ||
    GetCurrentObject(h,OBJ_FONT)!=GetStockObject(SYSTEM_FONT) ||
    GetDeviceCaps(h,LOGPIXELSY)<=96)
   return TextOutA(h,x,y,s,count);
 InitOnceExecuteOnce(&once,make_font,NULL,NULL);
 if(!baseline)return TextOutA(h,x,y,s,count);
 HGDIOBJ old=SelectObject(h,baseline);
 if(!old||old==HGDI_ERROR)return TextOutA(h,x,y,s,count);
 TEXTMETRICA m={0};
 if(!GetTextMetricsA(h,&m) || m.tmHeight!=16 || m.tmAscent!=13 || m.tmDescent!=3)
   SelectObject(h,old);
 BOOL ok=TextOutA(h,x,y,s,count);
 DWORD err=GetLastError();
 SelectObject(h,old);
 SetLastError(err);
 return ok;
}

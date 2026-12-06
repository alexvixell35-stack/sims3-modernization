// A DLL with static TLS for the rewind toy (C_LOAD_TLS): loading it makes the kernel swap every thread's TLS vector and ntdll
// free the old ones (LdrpHandleTlsData), the path that crashed the game after a rewind kept a thread (docs/270 §49.2).
#include <windows.h>

__declspec(thread) volatile int tlsCount;
extern "C" __declspec(dllexport) int touch() { return ++tlsCount; }
BOOL WINAPI DllMain(HINSTANCE, DWORD, LPVOID) { return TRUE; }

// Storage mount and two SDL entry points whose 64-bit flags mono cannot marshal
// (https://github.com/dotnet/runtime/issues/112262).
#include <emscripten/wasmfs.h>
#include <stdint.h>

int tw_mount_storage(void) {
    backend_t opfs = wasmfs_create_opfs_backend();
    return wasmfs_create_directory("/data", 0777, opfs);
}

void *SDL_CreateWindow(const char *title, int w, int h, uint64_t flags);
void *SDL__CreateWindow(const char *title, int w, int h, uint32_t flags) { return SDL_CreateWindow(title, w, h, flags); }
uint64_t SDL_GetWindowFlags(void *window);
uint32_t SDL__GetWindowFlags(void *window) { return (uint32_t)SDL_GetWindowFlags(window); }

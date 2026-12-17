// Test aid: pseudo terminals have no DTR/RTS, so pretend they do.
#define _GNU_SOURCE
#include <dlfcn.h>
#include <errno.h>
#include <stdarg.h>
#include <sys/ioctl.h>
int ioctl(int fd, unsigned long request, ...) {
  static int (*real)(int, unsigned long, ...);
  if (!real) real = dlsym(RTLD_NEXT, "ioctl");
  va_list v; va_start(v, request); void *arg = va_arg(v, void *); va_end(v);
  int r = real(fd, request, arg);
  if (r < 0 && (request == TIOCMGET || request == TIOCMSET || request == TIOCMBIS || request == TIOCMBIC)) {
    if (request == TIOCMGET) *(int *)arg = 0;
    errno = 0;
    return 0;
  }
  return r;
}

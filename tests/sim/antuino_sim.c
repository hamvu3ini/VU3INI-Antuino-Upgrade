// Simulated Antuino v2.1 for testing firmware and the Windows app without hardware.
// ATmega328P (simavr) + KS0108 display + Si5351a + mixer, crystal filter and AD8307 + knob + USB serial.
// Commands on stdin, see command(). Build: make
#include <simavr/sim_avr.h>
#include <simavr/sim_hex.h>
#include <simavr/avr_ioport.h>
#include <simavr/avr_adc.h>
#include <simavr/avr_twi.h>
#include <simavr/avr_uart.h>
#include <simavr/avr_eeprom.h>
#include <complex.h>
#include <math.h>
#include <pty.h>
#include <poll.h>
#include <termios.h>
#include <fcntl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <unistd.h>
#include <time.h>
#include <sys/ioctl.h>

#define MHZ 16000000ULL
static avr_t *avr;

// simavr re-applies pull-ups on every port write, so outside drivers must also be declared here
static void drive(char port, uint8_t mask, uint8_t value) {
  avr_ioport_external_t e = { .name = port, .mask = mask, .value = value };
  avr_ioctl(avr, AVR_IOCTL_IOPORT_SET_EXTERNAL(port), &e);
}

// ---------- KS0108 display ----------
typedef struct { uint8_t ram[8][64], page, y, start, on, out; } chip_t;
static chip_t chip[2];
static int pinE, pinRW, pinDI, cs[2];
static avr_irq_t *dataIrq[8];
static int lcdErrors;

static int selected(void) { return cs[0] && !cs[1] ? 0 : cs[1] && !cs[0] ? 1 : -1; }

static void lcdE(struct avr_irq_t *irq, uint32_t v, void *p) {
  if (v == (uint32_t)pinE) return;
  pinE = v;
  int n = selected();
  if (pinRW) {                                   // read
    if (n < 0) return;
    chip_t *c = &chip[n];
    if (v) {
      uint8_t d = pinDI ? c->out : 0;            // status: never busy
      drive('D', 0xE0, d << 5);
      drive('B', 0x1F, d >> 3);
      for (int i = 0; i < 8; i++) {              // toggled first, equal values are filtered out
        avr_raise_irq(dataIrq[i], !((d >> i) & 1));
        avr_raise_irq(dataIrq[i], (d >> i) & 1);
      }
    } else {
      drive('D', 0, 0);
      drive('B', 0, 0);
      if (pinDI) { c->out = c->ram[c->page][c->y]; c->y = (c->y + 1) & 63; }
    }
    return;
  }
  if (v) return;
  uint8_t bus = (avr->data[0x2B] >> 5) | (avr->data[0x25] & 0x1F) << 3;   // PORTD, PORTB
  for (int i = 0; i < 2; i++) {
    if (!cs[i]) continue;
    chip_t *c = &chip[i];
    if (pinDI) { c->ram[c->page][c->y] = bus; c->y = (c->y + 1) & 63; }
    else if ((bus & 0xC0) == 0x40) c->y = bus & 63;
    else if ((bus & 0xF8) == 0xB8) c->page = bus & 7;
    else if ((bus & 0xC0) == 0xC0) c->start = bus & 63;
    else if ((bus & 0xFE) == 0x3E) c->on = bus & 1;
    else lcdErrors++;
  }
}
static void lcdPin(struct avr_irq_t *irq, uint32_t v, void *p) { *(int *)p = v & 1; }
static int pixel(int x, int y) {
  chip_t *c = &chip[x / 64];
  return c->on ? (c->ram[y / 8][x % 64] >> (y % 8)) & 1 : 0;
}
static void lcdSave(const char *name) {
  FILE *f = fopen(name, "w");
  fprintf(f, "P1\n128 64\n");
  for (int y = 0; y < 64; y++) { for (int x = 0; x < 128; x++) fprintf(f, "%d ", pixel(x, y)); fprintf(f, "\n"); }
  fclose(f);
}

// ---------- Si5351a ----------
static uint8_t si[256];
static int siState, siReg, siWrites;
static void siTwi(struct avr_irq_t *irq, uint32_t value, void *param) {
  avr_irq_t *in = param;
  avr_twi_msg_irq_t v; v.u.v = value;
  if (v.u.twi.msg & TWI_COND_STOP) siState = 0;
  if (v.u.twi.msg & TWI_COND_START) {
    siState = 0;
    if ((v.u.twi.addr >> 1) == 0x60) {
      siState = 1;
      avr_raise_irq(in, avr_twi_irq_msg(TWI_COND_ACK, v.u.twi.addr, 1));
    }
  }
  if (siState && (v.u.twi.msg & TWI_COND_WRITE)) {
    avr_raise_irq(in, avr_twi_irq_msg(TWI_COND_ACK, v.u.twi.addr, 1));
    if (siState == 1) { siReg = v.u.twi.data; siState = 2; }
    else { si[siReg++ & 255] = v.u.twi.data; siWrites++; }
  }
}
static double xtalTrue = 27002470;
static double vco(int base) {
  double p3 = si[base] << 8 | si[base + 1] | (si[base + 5] & 0xF0) << 12;
  double p1 = (si[base + 2] & 3) << 16 | si[base + 3] << 8 | si[base + 4];
  double p2 = (si[base + 5] & 15) << 16 | si[base + 6] << 8 | si[base + 7];
  return p3 ? xtalTrue * (p1 + 512 + p2 / p3) / 128 : 0;
}
static double clockHz(int n) {
  int ctrl = si[16 + n], b = 42 + 8 * n;
  if (!ctrl || ctrl & 0x80) return 0;
  double pll = vco(ctrl & 0x20 ? 34 : 26);
  if (pll < 590e6 || pll > 905e6) return -1;                 // would not lock
  double p1 = (si[b + 2] & 3) << 16 | si[b + 3] << 8 | si[b + 4];
  double div = (si[b + 2] & 0x0C) == 0x0C ? 4 : (p1 + 512) / 128;
  if (div != 4 && (div < 6 || div > 900)) return -1;
  return pll / div / (1 << ((si[b + 2] >> 4) & 7));
}

// ---------- what is connected to the sockets ----------
static char load[32] = "open", dut[32] = "none";
static double lp[4], dp[4];
static double leakage = 0, tilt = 0, noiseMv = 0, offMv = 0;
static struct { double hz, dbm; } air[8];
static int airCount;

static double complex gammaOf(double hz) {
  if (!strcmp(load, "open")) return 1;
  if (!strcmp(load, "short")) return -1;
  double complex z;
  if (!strcmp(load, "r")) z = lp[0];
  else {                                                      // "ant": centre Hz, R, Q, cable loss dB
    z = lp[1] + I * lp[1] * lp[2] * (hz / lp[0] - lp[0] / hz);
    return (z - 50) / (z + 50) * pow(10, -2 * lp[3] / 20);
  }
  return (z - 50) / (z + 50);
}
static double dutDb(double hz) {
  if (!strcmp(dut, "none")) return -100;
  if (!strcmp(dut, "thru")) return -dp[0];
  if (!strcmp(dut, "bpf")) { double x = 2 * (hz - dp[0]) / dp[1]; return -dp[2] - 10 * log10(1 + pow(x, 6)); }
  if (!strcmp(dut, "stub")) {                                 // open cable of length m, velocity factor, across a tee
    double th = 2 * M_PI * hz * dp[0] / (299792458.0 * dp[1]);
    double complex zs = -I * 50 / tan(th) + 0.5;
    return 20 * log10(cabs(2 * zs / (2 * zs + 50)));
  }
  return -100;
}

static double detectorMv(void) {
  double lo = clockHz(2), total = pow(10, -95 / 10.0);
  const double fif = 24993000, odd[2] = {1, 3}, drop[2] = {0, 9.54};
  if (lo > 0) for (int src = 0; src < 2 + airCount; src++) {
    double f, p;
    if (src == 0) f = clockHz(1); else if (src == 1) f = clockHz(0); else f = air[src - 2].hz;
    if (f <= 0) continue;
    for (int h = 0; h < (src < 2 ? 2 : 1); h++) {
      double fs = f * odd[h];
      if (src == 0) p = -23 - drop[h] + 20 * log10(cabs(gammaOf(fs) + leakage));
      else if (src == 1) p = -10 - drop[h] + dutDb(fs);
      else p = air[src - 2].dbm;
      for (int k = 0; k < 2; k++) {
        double fl = lo * odd[k];
        if (fabs(fabs(fs - fl) - fif) < 4000 || fabs(fs + fl - fif) < 4000)
          total += pow(10, (p - drop[k] + tilt * fs / 1e6) / 10);
      }
    }
  }
  return offMv + 2246 + 25 * (10 * log10(total) + 23);
}

static double settled = 300; static avr_cycle_count_t lastSample;
static void adcTrigger(struct avr_irq_t *irq, uint32_t value, void *param) {
  union { avr_adc_mux_t m; uint32_t v; } u = { .v = value };
  avr_adc_mux_t mux = u.m;
  if (mux.kind != ADC_MUX_SINGLE || mux.src != 6) return;
  // the 12.5 k / 0.1 uF output filter of the AD8307 slows it down
  static double target; static int seen = -1;
  if (seen != siWrites) { target = detectorMv(); seen = siWrites; }
  double dt = (double)(avr->cycle - lastSample) / MHZ;
  settled = target + (settled - target) * exp(-dt / 1.25e-3);
  lastSample = avr->cycle;
  double mv = settled + noiseMv * ((rand() % 2001) / 1000.0 - 1);
  avr_raise_irq(avr_io_getirq(avr, AVR_IOCTL_ADC_GETIRQ, 6), mv < 0 ? 0 : (uint32_t)(mv + 0.5));
}
static void changed(void) { siWrites++; }

// ---------- knob ----------
static void portc(int pin, int v) {
  static uint8_t level = 0x0E;
  level = v ? level | 1 << pin : level & ~(1 << pin);
  drive('C', 0x0E, level);
  avr_raise_irq(avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ('C'), pin), v);
}

// ---------- USB serial ----------
static int master = -1, fifoRoom = 1;
static uint8_t rx[65536]; static unsigned rxIn, rxOut;
static char serialOut[1 << 20]; static size_t serialLen;
static void uartOut(struct avr_irq_t *irq, uint32_t v, void *p) {
  uint8_t c = v;
  if (master >= 0) { if (write(master, &c, 1) < 0) {} }
  else if (serialLen < sizeof serialOut - 1) serialOut[serialLen++] = c;
}
static void uartXon(struct avr_irq_t *irq, uint32_t v, void *p) { fifoRoom = 1; }
static void uartXoff(struct avr_irq_t *irq, uint32_t v, void *p) { fifoRoom = 0; }
static avr_cycle_count_t nextByte;
static void feedSerial(void) {
  if (rxOut == rxIn || !fifoRoom || avr->cycle < nextByte) return;
  avr_raise_irq(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_INPUT), rx[rxOut++ & 65535]);
  nextByte = avr->cycle + MHZ * 10 / 57600;
}

// ---------- running ----------
static int crashed;
static void run(double ms) {
  avr_cycle_count_t end = avr->cycle + (avr_cycle_count_t)(ms * MHZ / 1000);
  while (avr->cycle < end && !crashed) {
    int s = avr_run(avr);
    if (s == cpu_Crashed || s == cpu_Done) { crashed = 1; printf("CRASH pc=%x\n", avr->pc); }
    feedSerial();
  }
}
static uint32_t bootAddress;
static void reset(void) {
  avr_reset(avr);
  avr->pc = bootAddress;
  avr->codeend = avr->flashend;
  memset(si, 0, sizeof si);
  for (int i = 1; i < 4; i++) { portc(i, 0); portc(i, 1); }
  rxIn = rxOut = 0; nextByte = 0; fifoRoom = 1; crashed = 0;
}
static void loadHex(const char *name) {
  ihex_chunk_p chunk = NULL;
  int n = read_ihex_chunks(name, &chunk);
  for (int i = 0; i < n; i++) memcpy(avr->flash + chunk[i].baseaddr, chunk[i].data, chunk[i].size);
  printf("%s %s\n", n > 0 ? "OK" : "FAIL", name);
}
static uint8_t *eeprom(void) {
  avr_eeprom_desc_t d = { .ee = NULL, .offset = 0, .size = 1024 };
  static uint8_t *buf; if (!buf) buf = malloc(1024);
  d.ee = buf; avr_ioctl(avr, AVR_IOCTL_EEPROM_GET, &d); return buf;
}
static double wall(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec + t.tv_nsec / 1e9; }

static void command(char *l);
static int quit;
// Real-time run with the serial port on a pseudo terminal. Opening the port resets the chip, as DTR does.
static void serve(const char *link) {
  struct termios t; int s;
  openpty(&master, &s, NULL, NULL, NULL);
  tcgetattr(s, &t); cfmakeraw(&t); tcsetattr(s, TCSANOW, &t);
  unlink(link); if (symlink(ttyname(s), link)) perror("symlink");
  close(s);
  fcntl(master, F_SETFL, O_NONBLOCK); fcntl(0, F_SETFL, O_NONBLOCK);
  printf("SERVING %s\n", link); fflush(stdout);
  int open = 0; double t0 = wall(); avr_cycle_count_t c0 = avr->cycle;
  char line[256]; int n = 0;
  while (!quit) {
    struct pollfd p = { master, POLLIN, 0 };
    poll(&p, 1, 0);
    if (p.revents & POLLHUP) open = 0;
    else if (!open) { open = 1; reset(); printf("PORT OPENED, RESET\n"); fflush(stdout); }
    if (p.revents & POLLIN) {
      uint8_t b[256]; int k = read(master, b, sizeof b);
      for (int i = 0; i < k; i++) rx[rxIn++ & 65535] = b[i];
    }
    char c;
    while (read(0, &c, 1) == 1) { if (c == '\n') { line[n] = 0; n = 0; command(line); fflush(stdout); } else if (n < 255) line[n++] = c; }
    run(2);
    double ahead = (double)(avr->cycle - c0) / MHZ - (wall() - t0);
    if (ahead > 0.002) usleep(ahead * 1e6);
    if (ahead < -1) { t0 = wall(); c0 = avr->cycle; }
  }
}

static void command(char *l) {
  char a[200] = "", b[200] = ""; double v[5] = {0};
  int n;
  if (sscanf(l, "run %lf", v) == 1) run(v[0]);
  else if (sscanf(l, "hex %199[^\n]", a) == 1) loadHex(a);
  else if (sscanf(l, "eeprom %199[^\n]", a) == 1) {
    uint8_t d[1024]; FILE *f = fopen(a, "rb"); n = fread(d, 1, 1024, f); fclose(f);
    avr_eeprom_desc_t e = { .ee = d, .offset = 0, .size = n }; avr_ioctl(avr, AVR_IOCTL_EEPROM_SET, &e);
  }
  else if (sscanf(l, "saveeeprom %199[^\n]", a) == 1) { FILE *f = fopen(a, "wb"); fwrite(eeprom(), 1, 1024, f); fclose(f); }
  else if (sscanf(l, "saveflash %199[^\n]", a) == 1) { FILE *f = fopen(a, "wb"); fwrite(avr->flash, 1, 32768, f); fclose(f); }
  else if (sscanf(l, "boot %lf", v) == 1) bootAddress = v[0];
  else if (!strcmp(l, "reset")) reset();
  else if (sscanf(l, "lcd %199[^\n]", a) == 1) lcdSave(a);
  else if (sscanf(l, "turn %lf", v) == 1) {
    static const int seq[4] = {3, 2, 0, 1}; static int pos;   // A|B<<1, clockwise 3,2,0,1
    for (int i = 0; i < (int)fabs(v[0]) * 4; i++) {
      pos = (pos + (v[0] > 0 ? 1 : 3)) & 3;
      portc(3, seq[pos] & 1); portc(1, seq[pos] >> 1); run(v[1] ? v[1] : 12);
    }
  }
  else if (sscanf(l, "button %lf", v) == 1) portc(2, v[0] ? 0 : 1);
  else if (!strcmp(l, "press")) {                              // with contact bounce
    for (int i = 0; i < 3; i++) { portc(2, 0); run(1); portc(2, 1); run(1); }
    portc(2, 0); run(120);
    for (int i = 0; i < 3; i++) { portc(2, 1); run(1); portc(2, 0); run(1); }
    portc(2, 1); run(100);
  }
  else if (sscanf(l, "load %31s %lf %lf %lf %lf", load, lp, lp + 1, lp + 2, lp + 3) >= 1) changed();
  else if (sscanf(l, "dut %31s %lf %lf %lf %lf", dut, dp, dp + 1, dp + 2, dp + 3) >= 1) changed();
  else if (sscanf(l, "air %lf %lf", v, v + 1) == 2) { air[airCount].hz = v[0]; air[airCount++].dbm = v[1]; changed(); }
  else if (!strcmp(l, "noair")) { airCount = 0; changed(); }
  else if (sscanf(l, "leakage %lf", v) == 1) { leakage = v[0]; changed(); }
  else if (sscanf(l, "tilt %lf", v) == 1) { tilt = v[0]; changed(); }
  else if (sscanf(l, "noise %lf", v) == 1) noiseMv = v[0];
  else if (sscanf(l, "deaf %lf", v) == 1) { offMv = -v[0]; changed(); }
  else if (sscanf(l, "supply %lf", v) == 1) avr->vcc = avr->avcc = v[0];
  else if (!strncmp(l, "send ", 5)) { for (char *p = l + 5; *p; p++) rx[rxIn++ & 65535] = *p; rx[rxIn++ & 65535] = '\n'; }
  else if (!strcmp(l, "clocks")) printf("CLOCKS %.0f %.0f %.0f\n", clockHz(0), clockHz(1), clockHz(2));
  else if (!strcmp(l, "time")) printf("TIME %.1f\n", avr->cycle * 1000.0 / MHZ);
  else if (!strcmp(l, "status")) printf("STATUS crashed=%d lcderrors=%d on=%d%d pc=%x pinc=%02x portc=%02x\n", crashed, lcdErrors, chip[0].on, chip[1].on, avr->pc, avr->data[0x26], avr->data[0x28]);
  else if (!strcmp(l, "read")) { serialOut[serialLen] = 0; printf("SERIAL<<%s>>\n", serialOut); serialLen = 0; }
  else if (sscanf(l, "serve %199s", a) == 1) serve(a);
  else if (!strcmp(l, "quit")) quit = 1;
  else if (*l) printf("UNKNOWN %s\n", l);
  (void)b;
}

int main(void) {
  avr = avr_make_mcu_by_name("atmega328p");
  avr_init(avr);
  avr->frequency = MHZ; avr->vcc = avr->avcc = 5000; avr->aref = 0; avr->log = 0;
  memset(avr->flash, 0xFF, avr->flashend + 1);
  uint32_t f = 0;
  avr_ioctl(avr, AVR_IOCTL_UART_GET_FLAGS('0'), &f);
  f &= ~(AVR_UART_FLAG_STDIO | AVR_UART_FLAG_POLL_SLEEP);
  avr_ioctl(avr, AVR_IOCTL_UART_SET_FLAGS('0'), &f);
#define PIN(port, n) avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ(port), n)
  for (int i = 0; i < 8; i++) {
    dataIrq[i] = i < 3 ? PIN('D', 5 + i) : PIN('B', i - 3);
  }
  avr_irq_register_notify(PIN('D', 4), lcdPin, &pinRW);
  avr_irq_register_notify(PIN('D', 3), lcdPin, &pinDI);
  avr_irq_register_notify(PIN('B', 5), lcdPin, &cs[0]);
  avr_irq_register_notify(PIN('C', 0), lcdPin, &cs[1]);
  avr_irq_register_notify(PIN('D', 2), lcdE, NULL);
  static const char *names[2] = {"32>si.in", "8<si.out"};
  avr_irq_t *t = avr_alloc_irq(&avr->irq_pool, 0, 2, names);
  avr_irq_register_notify(t + 1, siTwi, t);
  avr_connect_irq(t, avr_io_getirq(avr, AVR_IOCTL_TWI_GETIRQ(0), TWI_IRQ_INPUT));
  avr_connect_irq(avr_io_getirq(avr, AVR_IOCTL_TWI_GETIRQ(0), TWI_IRQ_OUTPUT), t + 1);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_ADC_GETIRQ, ADC_IRQ_OUT_TRIGGER), adcTrigger, NULL);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUTPUT), uartOut, NULL);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUT_XON), uartXon, NULL);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUT_XOFF), uartXoff, NULL);
  reset();
  char line[512];
  while (!quit && fgets(line, sizeof line, stdin)) { line[strcspn(line, "\r\n")] = 0; command(line); printf(".\n"); fflush(stdout); }
  return crashed;
}

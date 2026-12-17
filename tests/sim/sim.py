"""Drives antuino_sim from the tests."""
import os, re, subprocess
HERE = os.path.dirname(os.path.abspath(__file__))

class Sim:
    def __init__(self, hexfile, eeprom=None):
        self.p = subprocess.Popen([os.path.join(HERE, "antuino_sim")], stdin=subprocess.PIPE,
                                  stdout=subprocess.PIPE, text=True, bufsize=1)
        self.do("hex " + hexfile)
        if eeprom: self.do("eeprom " + eeprom)
        self.do("reset")
    def do(self, *commands):
        out = []
        for c in commands:
            self.p.stdin.write(c + "\n"); self.p.stdin.flush()
            while True:
                l = self.p.stdout.readline()
                if not l: raise RuntimeError("simulator stopped")
                if l == ".\n": break
                out.append(l)
        return "".join(out)
    def ask(self, command, ms=1500):
        self.do("read", "send " + command, "run %d" % ms)
        return re.search(r"SERIAL<<(.*)>>", self.do("read"), re.S).group(1).replace("\r", "").strip().split("\n")
    def lcd(self, name): self.do("lcd " + name)
    def pixels(self):
        n = "/tmp/_lcd_%d.pbm" % os.getpid(); self.lcd(n)
        t = open(n).read().split()[3:]; os.remove(n); return t
    def close(self):
        self.p.stdin.write("quit\n"); self.p.stdin.close(); self.p.wait()

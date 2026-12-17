"""Firmware tests on the simulated Antuino. Run: pytest test_firmware.py"""
import os, random, sys
import pytest
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "sim"))
from sim import Sim
HEX = os.path.join(HERE, "..", "firmware", "build", "VU3INI_Antuino.hex")
# the stored settings of the real unit, read on 2026-12-17
OLD = bytes.fromhex("66069c0128066d005c00ffff5c00ffff4a00ffff0400ffff00000000") + b"\xff" * (1024 - 28)
BANDS = [1900000, 3700000, 5360000, 7150000, 10125000, 14175000, 18118000, 21225000, 24940000,
         28850000, 52000000, 146000000, 435000000]

@pytest.fixture
def sim(tmp_path):
    e = tmp_path / "old.bin"; e.write_bytes(OLD)
    s = Sim(HEX, str(e)); s.tmp = tmp_path
    s.do("run 3000", "read")
    yield s
    assert "crashed=0 lcderrors=0" in s.do("status")
    s.close()

def eeprom(s):
    n = str(s.tmp / "e.bin"); s.do("saveeeprom " + n); return open(n, "rb").read()

def reading(s):
    f = s.ask("R")[0].split(","); assert f[0] == "R", f
    return dict(freq=int(f[1]), mode=int(f[2]), value=int(f[3]) / 100, swr=int(f[4]) / 100, noisy=f[5] == "1", vcc=int(f[6]), span=int(f[7]))

def calibrate(s):
    s.do("load open"); assert s.ask("CO", 12000)[-1] == "OK"
    s.do("load short"); assert s.ask("CS", 12000)[-1] == "OK"

def sweep(s, first, step, n, ms=30000):
    out = s.ask("S%d,%d,%d" % (first, step, n), ms)
    assert out[0].startswith("S,BEGIN") and out[-1] == "S,END", (out[0], out[-1])
    d = [l.split(",") for l in out[1:-1]]
    assert [int(x[1]) for x in d] == list(range(n))
    return [int(x[2]) / 100 for x in d]

def test_splash_lasts_one_and_a_half_seconds(tmp_path):
    s = Sim(HEX); s.do("run 5"); shots = []
    for i in range(300): s.do("run 10"); shots.append((s.pixels()))
    s.close()
    from collections import Counter
    shown = Counter(map(tuple, shots[:220])).most_common(1)[0][1] * 10
    assert 1480 <= shown <= 1620

def test_factory_calibration_is_imported_and_left_alone(sim):
    g = sim.ask("G")[0].split(",")
    assert g[1:5] == ["0", "27002470", "1000", "1"]
    calibrate(sim)
    for c in ("F7100000", "M1", "P2", "B4", "K1010", "T27001000"): assert sim.ask(c) == ["OK"]
    assert eeprom(sim)[:64] == OLD[:64]
    sim.do("reset", "run 3000", "read"); assert reading(sim)["freq"] == 10125000

@pytest.mark.parametrize("leak,tilt", [(0, 0), (0.03, -0.02), (-0.04, 0.01)])
def test_swr_of_known_loads(sim, leak, tilt):
    sim.do("leakage %g" % leak, "tilt %g" % tilt, "noise 8"); calibrate(sim)
    for hz in (3600000, 7145000, 14200000, 28500000, 50100000, 146000000, 435000000):
        sim.ask("F%d" % hz)
        for ohms, swr in ((25, 2), (50, 1), (100, 2), (150, 3)):
            sim.do("load r %g" % ohms); got = reading(sim)["swr"]
            tolerance = {1: 0.12, 2: 0.22, 3: 0.35}[swr] if leak else 0.06
            assert abs(got - swr) <= tolerance, (hz, ohms, got)

def test_supply_voltage_does_not_matter(sim):
    calibrate(sim); sim.do("load r 100")
    for mv in (4500, 4800, 5000, 5250):
        sim.do("supply %d" % mv, "run 12000"); r = reading(sim)
        assert abs(r["swr"] - 2) < 0.08 and abs(r["vcc"] - mv) < 40, (mv, r)

def test_interference_warning(sim):
    calibrate(sim); sim.do("load r 100"); assert not reading(sim)["noisy"]
    sim.do("air 7145000 -30"); assert reading(sim)["noisy"]
    sim.do("noair"); assert not reading(sim)["noisy"]

def test_image_rejection(sim):
    sim.ask("M1"); sim.ask("F145000000")
    sim.do("air 145000000 -40"); assert abs(reading(sim)["value"] + 40) < 1
    sim.do("noair", "air %d -40" % (145000000 - 2 * 24993000))
    assert reading(sim)["value"] < -80
    sim.ask("I0"); assert reading(sim)["value"] > -45       # shows the old behaviour when switched off

def test_network_mode(sim):
    sim.ask("M2"); sim.do("dut thru 0"); sim.ask("F14000000"); a = reading(sim)["value"]
    sim.do("dut thru 6"); assert abs(a - reading(sim)["value"] - 6) < 0.3
    sim.do("dut bpf 14200000 1000000 1.5"); v = sweep(sim, 12000000, 50000, 101)
    assert abs(12 + 0.05 * v.index(max(v)) - 14.2) < 0.4
    assert "0" != sim.do("clocks").split()[1] and sim.do("clocks").split()[2] == "0"

def test_low_band_sweep_no_longer_blank(sim):
    calibrate(sim); sim.do("load ant 7100000 50 12 0")
    v = sweep(sim, 20000, 250000, 101); assert abs(20000 + 250000 * v.index(max(v)) - 7100000) <= 250000

def test_plot_on_unit_with_wide_span(sim):
    calibrate(sim); sim.ask("F7145000"); sim.ask("P0"); sim.do("load ant 7100000 50 12 0")
    sim.do("turn 8", "press", "run 6000"); sim.lcd(str(sim.tmp / "p.pbm"))
    t = sim.pixels(); rows = [t[i * 128 + 24:i * 128 + 125] for i in range(12, 63)]
    solid = sum(r.count("1") for r in rows); assert solid > 350
    sim.do("press", "run 300"); assert sim.ask("?")[0].startswith("ID,")

def test_every_band_over_usb(sim):
    for i, hz in enumerate(BANDS):
        assert sim.ask("B%d" % i) == ["OK"]; assert reading(sim)["freq"] == hz
    assert sim.ask("B13") == ["ERR,RANGE"]

def test_every_band_button_on_the_unit(sim):
    sim.ask("B0")
    for i, hz in enumerate(BANDS):
        sim.do("turn -9", "run 400", "turn 7", "press", "run 400")
        sim.do("turn -14", "run 300", "turn %d" % i if i else "run 1", "press", "run 600")
        assert reading(sim)["freq"] == hz, i
    before = reading(sim)["freq"]
    sim.do("turn -9", "run 400", "turn 7", "press", "run 400", "turn 14", "press", "run 400"); assert reading(sim)["freq"] == before

def test_knob_tunes_and_settings_survive_power_off(sim):
    sim.ask("F7145000"); sim.do("turn 1", "press", "turn 5", "press"); assert reading(sim)["freq"] == 7150000
    sim.do("turn -1", "press", "turn 7", "press"); assert reading(sim)["freq"] == 14150000
    sim.do("turn 4", "press", "run 500"); assert reading(sim)["mode"] == 1
    sim.do("turn 2", "press", "turn 2", "press"); assert reading(sim)["span"] == 2
    sim.do("reset", "run 3000", "read"); r = reading(sim)
    assert (r["freq"], r["mode"], r["span"]) == (14150000, 1, 2)

def test_knob_stops_at_the_limits(sim):
    sim.ask("F100000"); sim.do("press", "turn -5", "press"); assert reading(sim)["freq"] == 20000
    sim.ask("F499000000"); sim.do("press", "turn 5", "press"); assert reading(sim)["freq"] == 499999999

def test_clocks_over_the_whole_range(sim):
    sim.do("load r 50")
    rnd = random.Random(1)
    for hz in [20000, 100000, 470000, 999999, 1000000, 49999999, 50000000, 149999999, 150000000, 435000000, 499999999] + [rnd.randrange(20000, 499999999) for _ in range(25)]:
        sim.ask("F%d" % hz, 700); sim.ask("M0", 700); _, rf, br, lo = sim.do("clocks").split()
        src = hz if hz < 150e6 else hz // 3
        want = hz + 24993000 if hz < 50e6 else hz - 24993000 if hz < 150e6 else src - 8331000
        assert abs(int(br) - src) <= max(3, src * 4e-7) and abs(int(lo) - want) <= max(60, want * 4e-7), (hz, br, lo)
    sim.ask("M1"); sim.ask("F146000000"); assert reading(sim)["value"] < -85
    assert abs(int(sim.do("clocks").split()[3]) - 170993000) < 100      # divide-by-4 mode

def test_calibration_refuses_bad_conditions(sim):
    before = sim.ask("G"); assert sim.ask("CS", 12000)[-1] == "ERR,OPENFIRST"
    sim.do("deaf 1700"); assert sim.ask("CO", 12000)[-1] == "ERR,WEAK"; assert sim.ask("G") == before
    sim.do("deaf 0", "load open"); assert sim.ask("CO", 12000)[-1] == "OK"
    sim.do("load r 50"); assert sim.ask("CS", 12000)[-1] in ("ERR,MISMATCH", "ERR,WEAK")
    sim.do("load short"); assert sim.ask("CS", 12000)[-1] == "OK"
    assert sim.ask("CS", 12000)[-1] == "ERR,OPENFIRST"

def test_calibration_from_the_knob(sim):
    sim.do("button 1", "reset", "button 1", "run 2500", "button 0", "run 300")
    sim.do("press", "run 300", "load open", "press", "run 9000", "press", "run 200", "load short", "press", "run 9000", "press", "run 300")
    sim.do("turn 2", "press", "run 500", "read"); assert sim.ask("G")[-1].split(",")[1] == "2"

def test_crystal_calibration_from_the_knob(sim):
    sim.do("button 1", "reset", "button 1", "run 2500", "button 0", "run 300")
    sim.do("turn 1", "press", "run 500", "turn 4"); assert abs(int(sim.do("clocks").split()[1]) - 10000000) < 60
    sim.do("press", "run 300", "turn 1", "press", "run 500", "read"); assert sim.ask("G")[-1].split(",")[2] == "27002510"

def test_damaged_settings_fall_back(sim):
    e = bytearray(eeprom(sim)); e[70] ^= 0xFF; e[130] ^= 0x55
    n = sim.tmp / "bad.bin"; n.write_bytes(bytes(e)); sim.do("eeprom " + str(n), "reset", "run 3000", "read")
    assert sim.ask("G")[0].split(",")[2] == "27002470"; assert reading(sim)["freq"] == 7145000

def test_blank_memory(tmp_path):
    s = Sim(HEX); s.do("run 3000", "read"); assert s.ask("G")[0].split(",")[2] == "27000000"; assert reading(s)["freq"] == 14175000; s.close()

def test_bad_commands_are_refused(sim):
    cases = {"": None, "F": "ERR,COMMAND", "F-5": "ERR,COMMAND", "F19999": "ERR,RANGE", "F500000000": "ERR,RANGE",
             "F99999999999999": "ERR,RANGE", "M3": "ERR,RANGE", "P9": "ERR,RANGE", "K799": "ERR,RANGE", "K1251": "ERR,RANGE",
             "T1": "ERR,RANGE", "I2": "ERR,RANGE", "S": "ERR,NUMBER", "S1,1,1": "ERR,RANGE", "S7000000,0,10": "ERR,RANGE",
             "S7000000,1000,1002": "ERR,RANGE", "S7000000,1000,65537": "ERR,RANGE", "S400000000,4000000,1000": "ERR,RANGE",
             "S7000000,1000,10,4": "ERR,NUMBER", "Q": "ERR,COMMAND", "CX": "ERR,COMMAND", "A" * 60: "ERR,LONG"}
    for c, want in cases.items():
        if want: assert sim.ask(c) == [want], c
    assert sim.ask("?") == ["ID,VU3INI-ANTUINO,3.0.0"]

def test_random_bytes_do_no_harm(sim):
    rnd = random.Random(7); before = eeprom(sim)[:64]
    for _ in range(150): sim.do("send " + "".join(chr(rnd.choice([rnd.randrange(33, 127), 44, 48, 70])) for _ in range(rnd.randrange(1, 45))), "run 60")
    sim.do("run 60000", "read"); assert sim.ask("?", 3000)[-1].startswith("ID,"); assert eeprom(sim)[:64] == before

def test_sweep_can_be_stopped(sim):
    sim.do("read", "send S7000000,1000,1001", "run 500", "send X", "run 500")
    out = sim.do("read"); assert "S,STOPPED" in out and "S,END" not in out; assert sim.ask("?")[0].startswith("ID,")

def test_runs_for_a_long_time(sim):
    sim.do("noise 10", "run 120000"); assert sim.ask("?")[0].startswith("ID,")

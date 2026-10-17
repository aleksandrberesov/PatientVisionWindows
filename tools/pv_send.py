#!/usr/bin/env python3
"""pv_send.py - drive a running PatientVision monitor over TCP (stdlib only).

PatientVision listens on 5001 / 5002 / 8080 by default and accepts every VLN dialect on every port
(docs/protocol/tcp-protocol.md). Replies are printed as they arrive ("<-"), frames sent as "->".

Examples
  python pv_send.py preset tachy                    # PatientVision `parameters` preset, prints the ack
  python pv_send.py -p 5002 vitals --hr 150 --spo2 88  # NeoCryBaby-style vitals (no reply expected)
  python pv_send.py ecg --hr 75 --play 5            # CardioSimulator emulation: time, query, rhythm, start, stop
  python pv_send.py raw '{"type":"nibp","command":"measure"}'
  python pv_send.py status                          # monitor_status_request -> monitor_status
  python pv_send.py hello --events --listen 30      # subscribe to monitor_event pushes

Exit code: 0 when every expected reply arrived and was positive, 1 otherwise, 2 on connection errors.
"""

import argparse
import json
import math
import socket
import sys
import time
import uuid
from datetime import datetime

LEADS = ["I", "II", "III", "aVR", "aVL", "aVF", "V1", "V2", "V3", "V4", "V5", "V6"]
# Relative QRS/T amplitude per lead for the synthesized recording (rough 12-lead sinus morphology).
LEAD_GAIN = {"I": 0.6, "II": 1.0, "III": 0.45, "aVR": -0.8, "aVL": 0.2, "aVF": 0.7,
             "V1": -0.5, "V2": -0.2, "V3": 0.4, "V4": 1.1, "V5": 1.0, "V6": 0.8}
BASELINE_ADC = 1024
COUNTS_PER_MV = 1024

PRESETS = {
    "normal": {"ecg": {"hr": 72, "rhythm": "sinus", "pvc_per_min": 0}, "spo2": {"value": 98, "pulse": 72},
               "abp": {"sys": 120, "dia": 80}, "nbp": {"sys": 120, "dia": 80}, "resp_rate": 16,
               "co2": {"et": 38, "awrr": 16}, "temp": {"t1": 37.0, "t2": 37.2}},
    "tachy": {"ecg": {"hr": 145, "rhythm": "sinus"}, "spo2": {"value": 96, "pulse": 145},
              "abp": {"sys": 105, "dia": 65}, "resp_rate": 24, "co2": {"et": 34, "awrr": 24}},
    "brady": {"ecg": {"hr": 38, "rhythm": "sinus"}, "spo2": {"value": 94, "pulse": 38},
              "abp": {"sys": 88, "dia": 50}},
    "afib": {"ecg": {"hr": 125, "rhythm": "afib"}, "spo2": {"value": 95, "pulse": 110}},
    "vtach": {"ecg": {"hr": 180, "rhythm": "vtach"}, "spo2": {"value": 88, "pulse": 180},
              "abp": {"sys": 70, "dia": 40}},
    "vfib": {"ecg": {"hr": 0, "rhythm": "vfib"}, "spo2": {"value": 0, "pulse": 0},
             "abp": {"sys": 20, "dia": 15}, "co2": {"et": 10}},
    "asystole": {"ecg": {"hr": 0, "rhythm": "asystole"}, "spo2": {"value": 0, "pulse": 0},
                 "abp": {"sys": 15, "dia": 10}, "resp_rate": 0, "co2": {"et": 5, "awrr": 0}},
    "hypoxia": {"ecg": {"hr": 118, "rhythm": "sinus"}, "spo2": {"value": 82, "pulse": 118},
                "resp_rate": 30, "co2": {"et": 48, "awrr": 30}},
    "hypotension": {"ecg": {"hr": 122, "rhythm": "sinus"}, "abp": {"sys": 75, "dia": 40},
                    "nbp": {"sys": 78, "dia": 42}},
    "apnea": {"resp_rate": 0, "co2": {"et": 0, "awrr": 0}, "flow": {"rr": 0, "tv": 0, "mv": 0},
              "spo2": {"value": 89}},
    "cpr": {"ecg": {"hr": 0, "rhythm": "vfib"}, "spo2": {"value": 0, "pulse": 0}},
}


def new_id():
    return str(uuid.uuid4())


def encode(obj):
    """Compact, ASCII-only JSON line, the way every VLN encoder writes it."""
    return (json.dumps(obj, separators=(",", ":"), ensure_ascii=True) + "\n").encode("ascii")


class Conn:
    def __init__(self, host, port, timeout):
        self.sock = socket.create_connection((host, port), timeout=5)
        self.sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self.timeout = timeout
        self.buf = b""

    def send(self, obj, quiet=False):
        line = encode(obj)
        self.sock.sendall(line)
        if not quiet:
            text = line.decode("ascii").rstrip("\n")
            print("-> " + (text if len(text) <= 300 else text[:300] + "... (%d bytes)" % len(line)))

    def read_line(self, timeout=None):
        deadline = time.monotonic() + (self.timeout if timeout is None else timeout)
        while b"\n" not in self.buf:
            left = deadline - time.monotonic()
            if left <= 0:
                return None
            self.sock.settimeout(left)
            try:
                chunk = self.sock.recv(65536)
            except socket.timeout:
                return None
            if not chunk:
                return None
            self.buf += chunk
        line, self.buf = self.buf.split(b"\n", 1)
        text = line.decode("utf-8", "replace").strip()
        print("<- " + text)
        return text

    def expect_reply(self, request_id, timeout=None):
        """Reads lines until one carries request_id (or a timeout); returns it parsed, or None."""
        deadline = time.monotonic() + (self.timeout if timeout is None else timeout)
        while True:
            left = deadline - time.monotonic()
            if left <= 0:
                print("!! no reply for id %s" % request_id)
                return None
            text = self.read_line(left)
            if text is None:
                print("!! no reply for id %s" % request_id)
                return None
            try:
                obj = json.loads(text)
            except ValueError:
                continue
            if isinstance(obj, dict) and obj.get("id") == request_id:
                return obj

    def expect_silence(self, seconds):
        """True when nothing arrives for `seconds` (time / stop / vitals must not be answered)."""
        text = self.read_line(seconds)
        if text is not None:
            print("!! unexpected reply")
            return False
        return True

    def close(self):
        try:
            self.sock.close()
        except OSError:
            pass


def request(conn, obj):
    obj.setdefault("id", new_id())
    conn.send(obj)
    return conn.expect_reply(obj["id"])


def positive(reply):
    return reply is not None and reply.get("ok", True) is not False and reply.get("status") not in ("error", "no_data")


# ---- CardioSimulator emulation ----------------------------------------------------------------------------

def gauss(t, center, width):
    return math.exp(-0.5 * ((t - center) / width) ** 2)


def synth_recording(seconds, rate, hr):
    """10 s 12-lead sinus recording as raw ADC ints (baseline 1024, 1024 counts/mV)."""
    n = int(seconds * rate)
    period = 60.0 / max(hr, 20)
    leads = {lead: [] for lead in LEADS}
    for i in range(n):
        t = i / rate
        phase = (t % period) - 0.25 * period  # R peak a quarter into each beat
        p = 0.12 * gauss(phase, -0.16, 0.025)
        qrs = -0.1 * gauss(phase, -0.03, 0.01) + 1.0 * gauss(phase, 0.0, 0.012) - 0.25 * gauss(phase, 0.03, 0.012)
        tw = 0.3 * gauss(phase, 0.28, 0.05)
        for lead in LEADS:
            gain = LEAD_GAIN[lead]
            mv = p * abs(gain) + qrs * gain + tw * (gain if lead != "V1" else 0.2)
            leads[lead].append(max(0, min(2047, int(round(BASELINE_ADC + mv * COUNTS_PER_MV)))))
    return leads


def waveform_hash(leads):
    """CardioSimulator's FNV-1a 64 over the leads in ordinal token order (WaveformHash in the protocol doc)."""
    mask = (1 << 64) - 1
    prime = 1099511628211
    h = 14695981039346656037
    for token in sorted(leads.keys()):  # Python str ordering is ordinal (code point), like StringComparer.Ordinal
        for ch in token:
            h = ((h ^ ord(ch)) * prime) & mask
        h = ((h ^ ord("|")) * prime) & mask
        for s in leads[token]:
            u = s & 0xFFFFFFFF
            for shift in (0, 8, 16, 24):
                h = ((h ^ ((u >> shift) & 0xFF)) * prime) & mask
    return "%016x" % h


def cmd_ecg(conn, args):
    ok = True
    now = datetime.now().astimezone().isoformat(timespec="milliseconds")
    conn.send({"type": "time", "id": new_id(), "datetime": now})
    ok &= conn.expect_silence(0.3)

    leads = synth_recording(args.seconds, args.rate, args.hr)
    digest = waveform_hash(leads)
    query = {"type": "query", "id": new_id(), "pathology": args.pathology, "revision": "0", "hash": digest}
    conn.send(query)
    verdict = conn.expect_reply(query["id"])
    ok &= verdict is not None
    if verdict is not None and verdict.get("status") == "no_data":
        rhythm = {"type": "rhythm", "id": new_id(), "pathology": args.pathology, "revision": "0",
                  "sampleRate": args.rate, "leads": leads}
        conn.send(rhythm)
        ok &= positive(conn.expect_reply(rhythm["id"], max(conn.timeout, 10)))

    start = {"type": "start", "id": new_id(), "sampleRate": args.rate,
             "params": {"pathology": args.pathology, "name": args.name}}
    conn.send(start)
    ok &= positive(conn.expect_reply(start["id"]))
    if args.play > 0:
        time.sleep(args.play)
    if not args.no_stop:
        conn.send({"type": "stop", "id": new_id()})
        ok &= conn.expect_silence(0.3)

    # The server must now hold (pathology, hash): a repeat query answers "ok".
    again = {"type": "query", "id": new_id(), "pathology": args.pathology, "revision": "0", "hash": digest}
    conn.send(again)
    repeat = conn.expect_reply(again["id"])
    ok &= repeat is not None and repeat.get("status") == "ok"
    return ok


# ---- other commands -----------------------------------------------------------------------------------------

def cmd_preset(conn, args):
    params = json.loads(json.dumps(PRESETS[args.name]))
    ok = positive(request(conn, dict({"type": "parameters"}, **params)))
    if args.name == "cpr":
        until = time.monotonic() + args.hold
        while time.monotonic() < until:
            conn.send({"type": "cpr", "cpr": {"active": True, "ratePerMin": 110, "depthCm": 5.0, "ratio": "30:2"}})
            time.sleep(1.0)
    return ok


def cmd_vitals(conn, args):
    msg = {"type": "vitals", "heart": {"rate": args.hr, "heart_rate": args.hr}, "pressure": [args.sys, args.dia],
           "breath": {"rate": args.rr, "breath_rate": args.rr, "breath_type": "full"},
           "spo2": args.spo2, "etco2": args.etco2, "t_body": args.temp}
    conn.send(msg)
    return conn.expect_silence(0.3)


def cmd_raw(conn, args):
    obj = json.loads(args.json)
    if not isinstance(obj, dict) or "type" not in obj:
        print("raw JSON must be an object with a 'type'")
        return False
    if args.no_id:
        conn.send(obj)
        conn.read_line(args.wait)
        return True
    return request(conn, obj) is not None


def cmd_hello(conn, args):
    caps = ["events"] if args.events else []
    reply = request(conn, {"type": "hello", "protocol": "pv-1", "app": "pv_send", "version": "1.0",
                           "role": "controller", "capabilities": caps})
    if reply is None:
        return False
    until = time.monotonic() + args.listen
    while time.monotonic() < until:
        conn.read_line(until - time.monotonic())
    return reply.get("type") == "welcome"


def cmd_simple(conn, obj, expect_type=None):
    reply = request(conn, obj)
    if reply is None:
        return False
    return reply.get("type") == expect_type if expect_type else positive(reply)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("-H", "--host", default="127.0.0.1")
    ap.add_argument("-p", "--port", type=int, default=5002)
    ap.add_argument("--timeout", type=float, default=3.0, help="seconds to wait for each reply")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p = sub.add_parser("preset", help="PatientVision parameters preset")
    p.add_argument("name", choices=sorted(PRESETS))
    p.add_argument("--hold", type=float, default=10.0, help="cpr: seconds of cpr frames (1/s)")

    p = sub.add_parser("raw", help="send one raw JSON frame")
    p.add_argument("json")
    p.add_argument("--no-id", action="store_true", help="send as-is (no id added), just print what comes back")
    p.add_argument("--wait", type=float, default=1.0)

    p = sub.add_parser("vitals", help="NeoCryBaby-style vitals snapshot")
    p.add_argument("--hr", type=float, default=120)
    p.add_argument("--rr", type=float, default=40)
    p.add_argument("--spo2", type=float, default=93)
    p.add_argument("--etco2", type=float, default=38)
    p.add_argument("--sys", type=float, default=70)
    p.add_argument("--dia", type=float, default=40)
    p.add_argument("--temp", type=float, default=36.8)

    p = sub.add_parser("ecg", help="CardioSimulator emulation with a synthesized 12-lead recording")
    p.add_argument("--pathology", default="pv_demo_sinus")
    p.add_argument("--name", default="Synthesized sinus rhythm")
    p.add_argument("--seconds", type=float, default=10.0)
    p.add_argument("--rate", type=int, default=500)
    p.add_argument("--hr", type=float, default=72)
    p.add_argument("--play", type=float, default=0.0, help="seconds between start and stop")
    p.add_argument("--no-stop", action="store_true", help="leave the recording playing")

    p = sub.add_parser("hello", help="hello -> welcome")
    p.add_argument("--events", action="store_true", help="subscribe to monitor_event pushes")
    p.add_argument("--listen", type=float, default=0.0, help="seconds to keep printing pushed frames")

    sub.add_parser("ping", help="ping -> pong")
    sub.add_parser("status", help="monitor_status_request -> monitor_status")
    sub.add_parser("start", help="start (patient dialect, with id)")
    sub.add_parser("stop", help="stop (patient dialect, with id)")

    p = sub.add_parser("alarm", help="force or clear a custom alarm")
    p.add_argument("code")
    p.add_argument("--text")
    p.add_argument("--priority", default="high", choices=["high", "medium", "inop"])
    p.add_argument("--parameter")
    p.add_argument("--clear", action="store_true")

    p = sub.add_parser("nibp", help="NIBP command")
    p.add_argument("command", choices=["measure", "stop", "auto", "manual", "stat"])
    p.add_argument("--interval", type=int)

    sub.add_parser("hash", help="print the FNV-1a hash of the synthesized demo recording (no connection)")

    args = ap.parse_args(argv)
    if args.cmd == "hash":
        print(waveform_hash(synth_recording(10.0, 500, 72)))
        return 0

    try:
        conn = Conn(args.host, args.port, args.timeout)
    except OSError as e:
        print("cannot connect to %s:%d: %s" % (args.host, args.port, e))
        return 2
    try:
        if args.cmd == "preset":
            ok = cmd_preset(conn, args)
        elif args.cmd == "raw":
            ok = cmd_raw(conn, args)
        elif args.cmd == "vitals":
            ok = cmd_vitals(conn, args)
        elif args.cmd == "ecg":
            ok = cmd_ecg(conn, args)
        elif args.cmd == "hello":
            ok = cmd_hello(conn, args)
        elif args.cmd == "ping":
            ok = cmd_simple(conn, {"type": "ping"}, "pong")
        elif args.cmd == "status":
            ok = cmd_simple(conn, {"type": "monitor_status_request"}, "monitor_status")
        elif args.cmd in ("start", "stop"):
            ok = cmd_simple(conn, {"type": args.cmd, "intervalMs": 1000} if args.cmd == "start" else {"type": "stop"})
        elif args.cmd == "alarm":
            msg = {"type": "alarm", "code": args.code, "active": not args.clear, "priority": args.priority}
            if args.text:
                msg["text"] = args.text
            if args.parameter:
                msg["parameter"] = args.parameter
            ok = cmd_simple(conn, msg)
        elif args.cmd == "nibp":
            msg = {"type": "nibp", "command": args.command}
            if args.interval:
                msg["interval_min"] = args.interval
            ok = cmd_simple(conn, msg)
        else:
            ok = False
    except OSError as e:
        print("connection error: %s" % e)
        return 2
    finally:
        conn.close()
    print("OK" if ok else "FAILED")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())

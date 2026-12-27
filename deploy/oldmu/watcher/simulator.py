"""Loopback-only, single-worker OldMU duel runner. No database access."""
import hashlib
import http.server
import itertools
import json
import os
import secrets
import statistics
import subprocess
import threading
import time
from pathlib import Path

from prepare_sim import HOME, DLL

APP = Path(__file__).resolve().parent
HOST = '127.0.0.1:17863'
SPECS = ('BK', 'SM', 'ME', 'MGs', 'MGe')
OPTIONS = dict(pair=['all'] + ['-'.join(p) for p in itertools.combinations(SPECS, 2)],
               reset=[0, 5, 10, 20, 30], gear=[5, 6, 10], buffs=[1, 0],
               potions=[1, 0], count=[10, 50, 200, 1000])
lock = threading.Lock()
state = dict(running=False)
history = HOME / 'results.jsonl'


def schedule(params):
    if not isinstance(params, dict) or params.keys() != OPTIONS.keys():
        raise ValueError
    for k, values in OPTIONS.items():
        if type(params[k]) is not type(values[0]) or params[k] not in values:
            raise ValueError
    pairs = OPTIONS['pair'][1:] if params['pair'] == 'all' else [params['pair']]
    return [dict(A=x, B=y, N=params['count']//2, Tag=pair)
            for pair in pairs for x, y in itertools.permutations(pair.split('-'))]


def summarize(rows):
    results = []
    for pair in sorted(set(r['tag'] for r in rows)):
        sample = [r for r in rows if r['tag'] == pair]
        a, b = pair.split('-')
        wins = sum(r['winner'] == a for r in sample)
        losses = sum(r['winner'] == b for r in sample)
        times = [r['seconds'] for r in sample if r['winner']]
        results.append(dict(pair=pair, wins=wins, losses=losses, draws=len(sample)-len(times),
                            median=round(statistics.median(times), 2) if times else None))
    return results


def run(params, jobs):
    global state
    folder = HOME / 'runs' / secrets.token_hex(8)
    try:
        folder.mkdir(parents=True)
        (folder/'jobs.json').write_text(json.dumps(jobs))
        total = sum(j['N'] for j in jobs)
        tier = params['gear']
        env = {k: v for k, v in os.environ.items() if not k.startswith(('DUEL_', 'V1', 'LIVE_EXC'))}
        env.update(DUEL_SCEN=f"R{params['reset']}-{tier}-{tier}-std-all-all",
                   DUEL_SEED_OFFSET=str(secrets.randbelow(900000000)), DUEL_TIMEOUT='120',
                   DUEL_PAR='32', DUEL_POTIONS=str(params['potions']), DUEL_ALLOW_NO_POTIONS='1',
                   WATCHER_BUFFS=str(params['buffs']), V19_HUMAN='1', V19_LANES='1', V19_OPEN='80',
                   V15_START_MIN='2', V15_START_MAX='8', V15_VANISH_CAST='1', V15_PING='40',
                   V15_SPAWN=str(secrets.randbelow(100003)), V15_LEVEL_A='expert', V15_LEVEL_B='expert',
                   V15_CLIENT=str(HOME/'client.csv'), V15_POLICY=str(HOME/'policy.K.expert.json'),
                   V15_JOBS=str(folder/'jobs.json'), DUEL_OUT=str(folder/'out'))
        with (folder/'test.log').open('w') as log:
            proc = subprocess.Popen(['dotnet', 'test', str(HOME/'runtime'/DLL), '--filter',
                                     'FullyQualifiedName~DuelSim15.RunAsync'], cwd=HOME,
                                    stdout=log, stderr=subprocess.STDOUT, env=env,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
            path = folder/'out.jsonl'
            pos = 0
            rows = []
            while True:
                finished = proc.poll() is not None
                if path.exists():
                    with path.open('rb') as stream:
                        stream.seek(pos)
                        for line in stream:
                            if not line.endswith(b'\n'):
                                break
                            rows.append(json.loads(line))
                            pos += len(line)
                if (folder/'out.module').exists():
                    config = hashlib.sha256((folder/'out.json').read_bytes()).hexdigest()[:16].upper()
                    version = (folder/'out.module').read_text() + '-' + config
                    with lock:
                        state.update(version=version, done=len(rows), results=summarize(rows))
                if finished:
                    break
                time.sleep(2)
        if proc.returncode or len(rows) != total:
            raise RuntimeError('Incomplete run')
        lag = statistics.mean(r[s]['lag'] for r in rows for s in 'AB')
        result = dict(running=False, params=params, version=version, results=summarize(rows),
                      lag=round(lag, 3), date=int(time.time()), seed=env['DUEL_SEED_OFFSET'])
        with lock:
            with history.open('a') as stream:
                stream.write(json.dumps(result)+'\n')
            state = result
    except Exception as error:
        with lock:
            state = dict(running=False, error=f'{type(error).__name__} · {folder}/test.log')


class Handler(http.server.BaseHTTPRequestHandler):
    def respond(self, code, body, kind='application/json'):
        self.send_response(code)
        self.send_header('Content-Type', kind+'; charset=utf-8')
        self.send_header('Cache-Control', 'no-store')
        self.send_header('Content-Security-Policy', "default-src 'none'; connect-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; frame-ancestors 'none'")
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.headers.get('Host') != HOST:
            return self.send_error(403)
        if self.path == '/':
            return self.respond(200, (APP/'simulator.html').read_bytes(), 'text/html')
        if self.path != '/state':
            return self.send_error(404)
        with lock:
            recent = [json.loads(line) for line in history.read_text().splitlines()[-20:]] if history.exists() else []
            body = json.dumps(dict(current=state, history=recent[::-1], options=OPTIONS)).encode()
        self.respond(200, body)

    def do_POST(self):
        global state
        if (self.headers.get('Host') != HOST or self.path != '/run'
                or self.headers.get('Origin') != 'http://'+HOST
                or self.headers.get('Content-Type') != 'application/json'):
            return self.send_error(403)
        try:
            length = int(self.headers.get('Content-Length', '0'))
            if not 0 < length <= 512:
                raise ValueError
            params = json.loads(self.rfile.read(length))
            jobs = schedule(params)
        except ValueError:
            return self.send_error(400)
        with lock:
            if state['running']:
                return self.send_error(409)
            state = dict(running=True, done=0, total=sum(j['N'] for j in jobs), params=params)
            threading.Thread(target=run, args=(params, jobs)).start()
        self.respond(202, b'{}')


if __name__ == '__main__':
    http.server.ThreadingHTTPServer.allow_reuse_address = False
    with http.server.ThreadingHTTPServer(('127.0.0.1', 17863), Handler) as server:
        server.serve_forever()

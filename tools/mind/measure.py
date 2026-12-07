#!/usr/bin/env python3
"""Measures of a World's inner life, from snapshots of its activity feed (ADR 0073).

    python3 tools/mind/measure.py snapshot                # save the feed of every World now
    python3 tools/mind/measure.py report [files...]       # measures over saved snapshots

The feed keeps the last 300 activities of a World, about three hours, so a baseline has to be
saved while it is still there. Snapshots go to tools/mind/data/, which is not in git.
"""
import datetime
import glob
import json
import os
import re
import sys
import urllib.request

HOST = os.environ.get("PARTYTOWN_HOST", "https://proompting.party")
DATA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "data")
WORD = re.compile(r"[\w']+", re.UNICODE)
LIFE_SKIPS = {"happening", "lived", "want", "arrive", "leave"}
REFLEX = {"hold", "greet", "nod", "shout", "letin"}
INNER = {"mull", "stock"}


def fetch(path):
    request = urllib.request.Request(f"{HOST}/api/{path}", headers={"User-Agent": "partytown-measure/1", "Accept": "application/json"})
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def snapshot():
    os.makedirs(DATA, exist_ok=True)
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%MZ")
    for party in fetch("party"):
        acts = fetch(f"worlds/{party['id']}/activities?limit=300")
        if not acts:
            continue
        name = os.path.join(DATA, f"activities-{party['id'][:8]}-{stamp}.json")
        with open(name, "w") as out:
            json.dump(acts, out)
        print(f"{name}: {len(acts)} activities")


def words(text):
    return set(WORD.findall((text or "").lower()))


def overlap(a, b):
    x, y = words(a), words(b)
    return len(x & y) / min(len(x), len(y)) if x and y else 0.0


def trigrams(text):
    w = WORD.findall((text or "").lower())
    return {tuple(w[i:i + 3]) for i in range(len(w) - 2)}


def load(files):
    seen = {}
    for name in files:
        with open(name) as source:
            for a in json.load(source):
                seen[a["id"]] = a
    return sorted(seen.values(), key=lambda a: a["ts"])


def share(part, whole):
    return f"{part}/{whole} ({100 * part / whole:.0f}%)" if whole else "0/0"


def report(files, since=None, until=None):
    acts = load(files)
    if since:
        acts = [a for a in acts if a["ts"] >= since]
    if until:
        acts = [a for a in acts if a["ts"] < until]
    if not acts:
        print("no activities")
        return
    at = lambda ms: datetime.datetime.fromtimestamp(ms / 1000, datetime.timezone.utc).strftime("%Y-%m-%d %H:%M")
    hours = max((acts[-1]["ts"] - acts[0]["ts"]) / 3_600_000, 0.01)
    own = [a for a in acts if a["personaName"] != "World" and a["action"] not in LIFE_SKIPS]
    life = [a for a in own if a["action"] not in REFLEX]
    rest = [a for a in life if a["action"] == "rest"]
    declined = [a for a in rest if (a.get("summary") or "").startswith("thought better of it")]
    idle = [a for a in rest if a not in declined]
    inner = [a for a in life if a["action"] in INNER]
    failed = [a for a in life if a["action"] in ("fizzle", "error")]
    picks = [a for a in life if a not in idle and a not in inner]
    thoughts = [a for a in life if (a.get("thought") or "").strip()]

    by = {}
    for a in thoughts:
        by.setdefault(a["personaId"], []).append(a["thought"])
    pairs = near = echoes = followed = 0
    for mine in by.values():
        for i, t in enumerate(mine):
            before = mine[max(0, i - 5):i]
            if not before:
                continue
            followed += 1
            if any(overlap(t, b) >= 0.8 for b in before):
                near += 1
            if any(trigrams(t) & trigrams(b) for b in before):
                echoes += 1
            pairs += sum(1 for b in mine[:i] if overlap(t, b) >= 0.8)

    print(f"{len(acts)} activities, {at(acts[0]['ts'])} to {at(acts[-1]['ts'])} UTC ({hours:.1f} h), {len(by)} personas thinking")
    print(f"life turns                 {len(life)} ({len(life) / hours:.0f} an hour)")
    print(f"  with a thought           {share(len(thoughts), len(life))}")
    print(f"  idle rest, no thought    {share(len([a for a in idle if not (a.get('thought') or '').strip()]), len(life))}")
    print(f"  mulling or taking stock  {share(len(inner), len(life))} ({len(inner) / hours:.1f} an hour)")
    print(f"picks thought better of    {share(len(declined), len(picks))}")
    print(f"fizzles and errors         {share(len(failed), len(life))}")
    print(f"thought length             {sum(len(a['thought']) for a in thoughts) / max(1, len(thoughts)):.0f} chars on average")
    print(f"repeated thoughts          {100 * pairs / max(1, len(thoughts)):.1f} pairs per 100 (word overlap of 0.8 or more, same persona)")
    print(f"near-repeat of last five   {share(near, followed)}")
    print(f"shares a 3-word run with one of the last five  {share(echoes, followed)}")


def main():
    if len(sys.argv) < 2 or sys.argv[1] not in ("snapshot", "report"):
        print(__doc__)
        return 1
    if sys.argv[1] == "snapshot":
        snapshot()
        return 0
    args = sys.argv[2:]
    bounds = {}
    for flag in ("--since", "--until"):
        if flag in args:
            i = args.index(flag)
            bounds[flag[2:]] = int(datetime.datetime.fromisoformat(args[i + 1]).replace(tzinfo=datetime.timezone.utc).timestamp() * 1000)
            del args[i:i + 2]
    report(args or sorted(glob.glob(os.path.join(DATA, "activities-b1d8bb2a-*.json"))), **bounds)
    return 0


if __name__ == "__main__":
    sys.exit(main())

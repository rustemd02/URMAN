#!/usr/bin/env python3
"""Two-agent presence for URMAN. Only names of already published paths leave the checkout."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
BRANCHES = ("codex/urman-art", "codex/urman-partner")
CHAT = "docs/tasktracker/AGENT_CHAT.md"
TTL = 900
REF = "refs/notes/urman-live-"
# A note on the empty tree never links a local work-in-progress commit.
EMPTY = "4b825dc642cb6eb9a060e54bf8d69288fbee4904"


def git(*args, data=None):
    run = subprocess.run(["git", *args], cwd=ROOT, input=data, capture_output=True,
                         env={**os.environ, "GIT_TERMINAL_PROMPT": "0"}, timeout=60)
    if run.returncode:
        raise RuntimeError(run.stderr.decode("utf8", "replace").strip() or "Git недоступен")
    return run.stdout.decode("utf8", "strict").rstrip("\n")


def note_ref(branch):
    return REF + branch.split("-")[-1]


def fetch(branch, peer):
    # Explicit refs also work in single-branch sparse checkouts. Never pull,
    # switch, merge or stage anything in the worktree.
    names = ["refs/heads/" + b for b in BRANCHES] + [note_ref(b) for b in BRANCHES]
    refs = dict(line.split("\t")[::-1] for line in git("ls-remote", "--refs", "origin", *names).splitlines())
    specs = []
    for b in (branch, peer):
        if "refs/heads/" + b not in refs:
            raise RuntimeError("В origin нет ветки " + b)
        specs.append("refs/heads/" + b + ":refs/remotes/origin/" + b)
        ref = note_ref(b)
        if ref in refs:
            specs.append(ref + ":" + ref)
    git("fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", *specs)
    return refs


def read_note(ref, refs):
    if ref not in refs:
        return None
    raw = git("notes", "--ref=" + ref, "show", EMPTY)
    note = json.loads(raw)
    if not isinstance(note, dict) or not isinstance(note.get("time"), int) or not isinstance(note.get("paths"), list):
        raise ValueError("Повреждена запись активности")
    if any(not isinstance(p, str) or not p.isprintable() for p in note["paths"]):
        raise ValueError("Не удалось прочитать список путей")
    return note


def publish(branch, paths, now):
    ref = note_ref(branch)
    # A separate notes history, no user index. Push only that ref, never HEAD.
    value = json.dumps({"time": now, "paths": sorted(paths)}, ensure_ascii=False).encode()
    git("hash-object", "-w", "-t", "tree", "--stdin", data=b"")
    git("-c", "user.name=URMAN " + branch.split("-")[-1], "-c", "user.email=presence@localhost",
        "notes", "--ref=" + ref, "add", "-f", "-F", "-", EMPTY, data=value)
    git("push", "--quiet", "origin", ref + ":" + ref)


def files(*args):
    return set(filter(None, git("diff", "--no-renames", "--name-only", "-z", *args, "--").split("\0"))) - {CHAT}


def under(name, scope):
    return name == scope or name.startswith(scope + "/")


def conflicts(first, second):
    return {p if len(p) > len(q) else q for p in first for q in second if under(p, q) or under(q, p)}


def report(label, paths):
    if paths:
        print(label + "  " + ", ".join(sorted(paths)), flush=True)


def sync(branch, mode, scopes):
    if git("branch", "--show-current") != branch:
        raise RuntimeError("Ветка изменилась. Перезапустите наблюдение.")
    peer = next(b for b in BRANCHES if b != branch)
    refs = fetch(branch, peer)
    now = int(time.time())
    remote = "refs/remotes/origin/"
    if mode == "release":
        publish(branch, set(), now)
        print("Заявка снята.", flush=True)
        return 0
    base = git("merge-base", "HEAD", remote + peer)
    incoming = files(base, remote + peer)
    working = files("HEAD") | files("--cached", "HEAD")
    local = files(base, "HEAD") | working
    known = set(git("ls-tree", "-r", "--name-only", "-z", remote + branch).split("\0"))
    for scope in scopes:
        if not scope or not scope.isprintable() or not any(under(p, scope) for p in known):
            raise ValueError("Укажите опубликованный путь от корня репозитория или каталог для новых файлов.")
    # No new filenames, local configuration, file content, machine identity, or messages.
    active = {p for p in working & known if p.isprintable() and not p.endswith((".import", ".uid"))}
    active.update(scopes)
    theirs = read_note(note_ref(peer), refs)
    fresh = theirs is not None and -60 <= now - theirs["time"] <= TTL
    claimed = set(theirs["paths"]) if fresh else set()
    print(time.strftime("%H:%M:%S"), branch, "↔", peer, refs["refs/heads/" + peer][:10], flush=True)
    if not fresh:
        print("Нет свежей отметки напарника. Занятость неизвестна.", flush=True)
    elif not claimed:
        print("Напарник освободил файлы.", flush=True)
    report("В работе у напарника", claimed)
    report("Изменено в его ветке после расхождения", incoming)
    overlap = conflicts(local | active, claimed | incoming)
    if mode in ("claim", "watch") and not overlap:
        previous = read_note(note_ref(branch), refs)
        if not previous or previous["paths"] != sorted(active) or now - previous["time"] >= TTL // 3:
            publish(branch, active, now)
            report("Моя отметка", active)
    if overlap:
        report("ПЕРЕСЕЧЕНИЕ. Отложите эти файлы и сверьте изменения", overlap)
        return 2
    print("По доступным данным пересечений нет.", flush=True)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("check", "claim", "watch", "release"))
    parser.add_argument("paths", nargs="*", help="Файлы или каталоги относительно корня")
    args = parser.parse_args()
    branch = git("branch", "--show-current")
    if branch not in BRANCHES:
        parser.error("Нужна ветка " + " или ".join(BRANCHES))
    scopes = {p.replace("\\", "/").rstrip("/") for p in args.paths}
    if args.mode != "watch":
        return sync(branch, args.mode, scopes)
    try:
        while True:
            if sync(branch, "watch", scopes) == 2:
                return 2
            time.sleep(60)
    except KeyboardInterrupt:
        return sync(branch, "release", set())


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (RuntimeError, ValueError, OSError, subprocess.TimeoutExpired) as exc:
        print("Синхронизация не подтверждена.", exc, file=sys.stderr)
        sys.exit(1)

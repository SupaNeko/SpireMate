"""Check real game process snapshots, persisted journal and end-to-end co-op results."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re


def require(ok: object, why: str):
    if not ok:
        raise RuntimeError(why)


def match(pattern: str, log: str):
    hit = re.search(pattern, log)
    require(hit, f"Missing expected log line {pattern}")
    return hit


def digest(records: list[dict]) -> str:
    data = "|".join("{Number}:{Id}:{Floor}:{Turn}:{Text}".format(**n) for n in records)
    return hashlib.sha256(data.encode("utf-8")).hexdigest().upper()[:12]


def verify_chests(args, host, logs, entries):
    chests = args.floors - 1
    expected = chests * args.mates
    awards = re.findall(r"LAB awarded ([^\r\n]+)", host)
    require(len(awards) == chests, "Missing post-animation inventory")
    for peer in logs.values():
        require(awards == re.findall(r"LAB awarded ([^\r\n]+)", peer), "Peer disagrees on chest inventory")
    pattern = r"Treasure vote player=(\d+) index=(\d+) wants=(\w+)"
    votes = re.findall(pattern, host)
    results = re.findall(r"Treasure result player=(\d+) type=(\w+) wanted=(\w+)(?: actual=(\w+))?", host)
    if args.scenario == "empty":
        require(not votes and not results, "Voted or awarded a relic on an empty chest")
        require(len(set(awards)) == 1, "Inventory changed between empty chests")
        require(sum(n["Text"] == "宝箱中没有遗物" for n in entries) == expected, "Missing empty chest journal")
        return

    require(len(votes) == expected, "Missing or duplicate AI vote")
    require(len(results) == expected, "Missing or duplicate award result")
    if args.scenario == "early":
        for peer in logs.values():
            early = re.findall(r"LAB first human vote floor=(\d+) index=\d+ beforeAI=True", peer)
            require(early == [str(i) for i in range(1, chests + 1)], "Human didn't vote first on every floor")
        if args.baseline:
            # Same seed, role and preceding rewards. Only change which seat picks first.
            prior = (args.baseline / "host.log").read_text("utf-8", errors="replace")
            require("LAB proactive vote" in prior, "Baseline must use the rolls scenario")
            require(awards[:-1] == re.findall(r"LAB awarded ([^\r\n]+)", prior)[:chests-1], "Different inventory before vote")
            require(votes == re.findall(pattern, prior)[:expected], "Human vote order changed AI preference")
            print(f"Identical independent preferences for {len(votes)} choices")

    for floor, snapshot in enumerate(awards, start=1):
        group = slice((floor - 1) * args.mates, floor * args.mates)
        choices = {seat: preferred for seat, index, preferred in votes[group]}
        inventory = dict(pair.split("=", 1) for pair in snapshot.split(" / "))
        require(len(choices) == args.mates, f"Duplicate vote on floor {floor}")
        require(set(choices) == {r[0] for r in results[group]}, f"Wrong awards on floor {floor}")
        for seat, outcome, wanted, actual in results[group]:
            require(choices[seat] == wanted, "Award result lost original vote")
            notes = [n["Text"] for n in entries if str(n["Id"]) == seat and n["Floor"] == floor]
            require(len(notes) >= 2 and notes[0].startswith("宝箱首选  "), "Missing first choice in journal")
            preferred = notes[0].removeprefix("宝箱首选  ")
            if outcome == "NoRemainder":
                require(args.scenario == "shortage" and not actual, "Unexpected loss without consolation")
                require(inventory[seat] != wanted, "Unsuccessful seat received contested item")
                require(notes[1] == f"未抢到{preferred}，没有剩余遗物", "Missing loss in journal")
            else:
                require(inventory[seat] == actual, "Award missing from inventory")
                if outcome == "ConsolationPrize":
                    require(wanted != actual, "Lost roll but still received contested item")
                    require(notes[1].startswith(f"未抢到{preferred}，改获  "), "Missing consolation in journal")
                else:
                    require(outcome in ("FoughtOver", "OnlyOnePlayerVoted") and wanted == actual, "Wrong winner or prize")
                    if args.scenario == "rolls" and args.mates == 1:
                        require(outcome == "FoughtOver", "Forced contest did not take place")
                    result = "争夺成功  " if outcome == "FoughtOver" else "获得遗物  "
                    require(notes[1] == result + preferred, "Missing win in journal")
            if args.scenario == "shortage":
                require(list(inventory.values()).count(wanted) == 1, "Sole relic must go to exactly one seat")
    if args.scenario == "rolls":
        print(f"Proactive rolls: {len(results)}, wins={host.count('type=FoughtOver')}, consolation={host.count('type=ConsolationPrize')}")


def check(args):
    logs = {p.stem: p.read_text("utf-8", errors="replace") for p in args.logs.glob("*.log")}
    require(len(logs) == args.humans, "Missing game log")
    host = next(log for role, log in logs.items() if not role.startswith("client"))
    observed = set()
    for role, log in logs.items():
        errors = re.findall(r"^.*(?:\[ERROR\]|\w+Exception:|Unidentified prompt|[Cc]hecksum mismatch|[Dd]ivergence detected|[Dd]esync detected).*", log, re.M)
        require(not errors, f"{role} errors: {errors[:2]}")
        goal = str(args.floors)
        if args.scenario == "journey":
            goal = match(r"LAB VICTORY reached final room after (\d+) floors, act=2", log)[1]
        final = match(rf"LAB PASS {role} {goal} (seats={args.mates + args.humans} [^\r\n]+)", log)
        records = match(r"LAB log (\d+) digest=(\w+) names=([^\r\n]+)", log)
        require(len(records[3].split(",")) == args.mates, f"{role} lost AI seats")
        observed.add((final[1], records.groups()))
        if args.scenario == "rooms" and args.floors >= 6:
            for page in range(4):
                require(f"LAB page {page} bounds=" in log, f"{role} missing viewer page {page}")
            require("LAB review completed" in log, f"{role} could not review battle actions")
        if args.scenario == "rolls":
            require(log.count("LAB proactive vote") == args.floors - 1, f"{role} missing proactive vote")
            require(log.count("LAB contest ") == args.floors - 1, f"{role} did not contest")
    require(len(observed) == 1, "Clients disagree on end state or journal")
    if args.humans > 1 and "load" not in logs:
        require("LAB bound loopback" in host, "Loopback binding not confirmed")
    if args.fallback:
        require("Using fallback:" in host, "Fallback was not exercised")
    else:
        require("Using fallback:" not in host, "Unexpected inference error")
    sidecar = list((args.logs / "profile-1").glob("**/SpireMate/history/*.json"))
    require(len(sidecar) == 1, "Missing history snapshot")
    journal = json.loads(sidecar[0].read_text("utf-8-sig"))
    entries = journal["Records"]
    count, checksum, names = next(iter(observed))[1]
    require(len(entries) == int(count) and digest(entries) == checksum, "History incomplete at vanilla checkpoint")
    if args.scenario in {"rolls", "early", "shortage", "empty"}:
        verify_chests(args, host, logs, entries)
    if "load" in logs:
        initial = match(r"LAB ready to load \d+ history=(\d+) digest=(\w+)", host)
        require(digest(entries[:int(initial[1])]) == initial[2], "Earlier journal was lost during resume")
    if args.scenario == "removal":
        for text in ("商店  移除卡牌", "选择移除", "移除卡牌  "):
            require(sum(n["Text"].startswith(text) for n in entries) == args.mates, "Missing removal journal entry")
    if args.scenario == "delayed":
        require("LAB early map request" in host, "Did not exercise early map input")
        require("LAB rewards before departure" in host, "AI did not finish rewards before leaving")
    if args.scenario == "ally":
        require("LAB ally energy target=" in host, "No multiplayer card played")
    print(f"Verified {args.scenario}, {len(logs)} game process(es), {args.mates} AI, {count} journal records, digest {checksum}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", type=Path)
    parser.add_argument("scenario")
    parser.add_argument("humans", type=int)
    parser.add_argument("mates", type=int)
    parser.add_argument("floors", type=int)
    parser.add_argument("--fallback", action="store_true")
    parser.add_argument("--baseline", type=Path, help="Optional reference rolls profile directory for early votes")
    check(parser.parse_args())

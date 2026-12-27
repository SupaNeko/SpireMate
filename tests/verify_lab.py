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
    # Players can read entirely different languages while sharing the same notices.
    data = "|".join("{Number}:{Id}:{Floor}:{Turn}:".format(**n) + (n.get("Payload") or n["Text"]) for n in records)
    return hashlib.sha256(data.encode("utf-8")).hexdigest().upper()[:12]


def verify_queen(args, host, logs, entries):
    if args.scenario not in {"queen", "queenLocked", "queenReject", "queenSupport", "queenSupportReject"}:
        return
    for role, log in logs.items():
        require("LAB queen advanced round=4" in log and "PUPPET_STRINGS_MOVE" in log,
                f"{role} never progressed through the Queen's bindings")
    require(not re.search(r"LAB queen seat=.* bad=[1-9]", host), "Policy was offered an illegal action")
    seats = set(re.findall(r"LAB queen seat=(\d+)", host))
    require(len(seats) == args.mates, "Missing Queen AI diagnostics")
    for seat in seats:
        for turn in (2, 3):
            match(rf"LAB queen sent seat={seat} turn={turn} action=EndPlayerTurnAction", host)
        match(rf"LAB queen seat={seat} turn=[23] .*blocked=[1-9]", host)
        if args.scenario in {"queenLocked", "queenSupport"}:
            match(rf"LAB queen seat={seat} turn=2 energy=3 bound=2 blocked=2 bad=0 pick=EndTurn", host)
        if args.scenario in {"queenReject", "queenSupportReject"}:
            attempts = re.findall(rf"LAB queen late veto card=\w+ seat={seat}\b", host)
            require(1 <= len(attempts) <= 3, "Rejected row was retried indefinitely or never tested")
            if args.scenario == "queenSupportReject":
                match(rf"LAB queen late veto card=BEAM_CELL seat={seat}\b", host)
            notes = [n for n in entries if str(n["Id"]) == seat and n["Turn"] == 2
                     and '"log.playRejected"' in (n.get("Payload") or "")]
            require(len(notes) == len(attempts), "F8 did not record each refused attempt exactly once")
            require(f"LAB queen sent seat={seat} turn=2 action=PlayCardAction" not in host, "Disallowed action sent")
            match(rf"LAB queen sent seat={seat} turn=3 action=PlayCardAction", host)


def verify_party(args, host):
    if not args.scenario.startswith("party"):
        return
    path = args.logs / "profile-1" / "SpireMateLabHost" / "settings.json"
    party = json.loads(path.read_text("utf-8-sig"))["lastLocalParty"]
    if args.scenario in {"partySave", "partyEdit", "partyOnline"}:
        require("LAB party unchanged before start" in host, "Preset changed before game start")
    if args.scenario in {"partyRestore", "partyFallback"}:
        require("LAB party prefilled before edits" in host, "Did not inspect initial lobby controls")
    if args.scenario == "partyOnline":
        require(party["model"] == "Universal" and len(party["seats"]) == 3,
                "Online party overwrote the local preset")
        return
    rows = re.findall(r"LAB seat (\d+) name=(\S+) role=(\w+) choices=", host)
    modes = dict(re.findall(r"LAB timing (\d+) mode=(\w+)", host))
    expected = [{"name": name, "character": role, "timing": modes[seat]} for seat, name, role in rows]
    require(party["model"] == args.model.title() and len(expected) == args.mates and party["seats"] == expected,
            "Saved local party differs from displayed names, classes, model, order or timing")


def verify_events(args, host, logs, entries):
    require(args.floors == 5, "Use the four-event fixture with -Floors 5")
    seats = set(re.findall(r"Controlling \w+ AI=(\d+).*routes=Independent sharedEvents=Independent", host))
    require(len(seats) == args.mates, "Independent route and event settings were not applied")
    pattern = r"LAB event applied floor=(\d+) page=(\d+) player=(\d+) effect=(\d+)"
    effects = re.findall(pattern, host)
    require(len(effects) == 5 * (args.humans + args.mates), "Missing or duplicate event callback")
    for role, log in logs.items():
        require(sorted(effects) == sorted(re.findall(pattern, log)), f"{role} applied different event effects")
        require("Event waiting " not in log, f"{role} unresolved event")
    for seat in seats:
        actual = [(f, page, effect) for f, page, who, effect in effects if who == seat]
        require([x[:2] for x in actual] == [("1", "1"), ("1", "2"), ("2", "1"), ("2", "2"), ("3", "1")],
                f"{seat} skipped or repeated an event page")
        require([x[2] for x in actual[:4]] == ["0", "1", "0", "0"],
                f"{seat} incorrect follow, lethal guard or shared event")
        notes = [n["Text"] for n in entries if str(n["Id"]) == seat]
        for part, count in (("兼容处理 · 跟随房主", 3), ("兼容处理 · 随机选择", 2),
                            ("地图兼容 · 跟随房主", 1), ("全队结果", 3)):
            require(sum(part in t for t in notes) == count, f"{seat} unexpected journal count for {part}")
        match(rf"Map vote player={seat} .*compatibility=no-standard-route", host)
        match(rf"LAB event re-evaluated player={seat}\b", host)
        final = [n["Text"] for n in entries if str(n["Id"]) == seat and n["Floor"] == 4]
        require(any("公共事件" in t and "自主投票" in t for t in final) and all("兼容" not in t for t in final),
                "Did not return to independent voting on the next vanilla event")
    require(host.count("SpireNet Event ") == args.mates, "Unexpected model use on modded or vanilla event")
    print(f"Verified {len(effects)} event effects per peer, fallback route and restored independent votes")


def verify_play_pause(args, host, logs):
    if args.scenario != "pause":
        return
    transitions = re.findall(r"AI combat (paused|resumed) host=\d+ seats=(\d+)", host)
    require(transitions == [(state, str(args.mates)) for state in ["paused", "resumed"] * 2],
            "expected two complete host holds for every AI")
    sections = re.split(r"AI combat (?:paused|resumed) host=", host)
    require("LAB pause human played " in sections[1] and "LAB pause host ending" in sections[3],
            "missing the host's play or end while held")
    require(all("LAB pause AI action=" not in sections[i] for i in (1, 3)), "AI acted while paused")
    require("LAB pause AI action=" in sections[2] and "LAB pause automatic release" in sections[4],
            "AI failed to act after manual release or host end did not release the AI")
    require(re.findall(r"LAB pause clicked stop=(True|False)", host) == ["True", "False", "True"],
            "wrong character bubble actions")
    for role, log in logs.items():
        require("Attempt to disconnect a nonexistent connection" not in log, f"{role} bad signal cleanup")
        if role.startswith("client"):
            require(log.count("LAB pause guest status only") == log.count("LAB pause guest resumed") == 2 and
                    "LAB pause clicked" not in log, f"{role} wrong guest status or permissions")


def verify_card_help(args, host, logs, entries):
    if args.scenario in {"unknownChain", "gainChain", "unknownShop", "unknownTemp"}:
        for role, log in logs.items():
            if role.startswith("client"):
                require("LAB unknown guest read-only" in log and "LAB unknown host click" not in log,
                        "required pick not host-only")
            if args.scenario in {"unknownChain", "gainChain"}:
                for marker in ("safe button=1", "bundle ok", "grid count=", "forced removal mirror ok", "fixed and gold ok"):
                    require(log.count("LAB gain " + marker) == args.mates, f"{role} incorrect or missing {marker}")
            if args.scenario == "unknownTemp":
                require(log.count("LAB unknown temporary player=") >= 2, "missing temporary card prompts")
        count = host.count("LAB unknown host click player=")
        if args.scenario in {"unknownChain", "gainChain"}:
            require(sum('"log.mandatory"' in (n.get("Payload") or "") for n in entries) == args.mates,
                    "missing unavoidable pick explanation or false positive")
            if args.build == "v0.115.0":
                require(host.count("LAB gain optional bundle skipped player=") == args.mates,
                        "did not decline a vetoed optional bundle")
        if args.scenario == "unknownShop":
            prices = re.findall(r"LAB unknown shop price=(\d+)", host)
            require(count == args.mates == len(prices) and
                    sorted(prices) == sorted(re.findall(r"Shop MerchantCardEntry cost (\d+)", host)),
                    "wrong shop price or wrong item")
        elif args.scenario == "unknownChain":
            require(count == 5 * args.mates, "expected event, bundle, grid, confirm, and fixed reward")
        elif args.scenario == "unknownTemp":
            require(count >= 2 and count == host.count("LAB unknown temporary player="),
                    "a temporary card was vetoed or automatically selected")
        else:
            require(count == 0, "known automatic selections requested help")
        return
    if args.scenario in {"unknown", "unknownVeto", "unknownOff"}:
        manual = args.scenario != "unknownOff"
        for role, log in logs.items():
            require(log.count("LAB unknown injected player=") == args.mates, f"{role} missing modded reward")
            if role.startswith("client"):
                require("LAB unknown guest read-only" in log and "LAB unknown host click" not in log,
                        f"{role} unknown-card control was not host-only")
        result = re.findall(r"LAB unknown resolved player=(\d+) card=(\w+) manual=(\w+)", host)
        require(len(result) == args.mates and all(mode == str(manual) for _, _, mode in result),
                "missing or duplicate unknown-card result")
        clicks = re.findall(r"LAB unknown host click player=(\d+) waited=(\d+) index=(-?\d+)", host)
        notes = [n for n in entries if '"assist.record"' in (n.get("Payload") or "")]
        if manual:
            require("LAB unknown closed while waiting" in host and all(int(ms) >= 5600 for _, ms, _ in clicks),
                    "closing F8 or the ordinary timeout resolved a required pick")
            require(sorted(x[0] for x in clicks) == sorted(x[0] for x in result) and len(notes) == args.mates,
                    "host choices and journal actions differed")
            require(all((card == "LAB_SPARK") == (args.scenario == "unknown") for _, card, _ in result),
                    "mismatched mod-card eligibility")
            require("SpireNet CardReward " not in host, "inference took over a required answer")
        else:
            require(not clicks and not notes, "automatic choice requested intervention")
        return
    if args.scenario == "veto":
        match(r"LAB Outrage veto player=\d+ picked=(?!OUTRAGE)\w+", host)
        return
    if args.scenario not in {"choiceAuto", "choiceAssist", "choiceRecover", "brain", "brainAuto", "brainAssist"}:
        return
    assisted = [n for n in entries if '"assist.record"' in (n.get("Payload") or "")]
    brain = args.scenario.startswith("brain")
    seats = re.findall(r"Controlling \w+ AI=(\d+)", host)
    if brain:
        for seat in seats:
            branches = re.findall(rf"Event BRAIN_LEECH player={seat} .* -> BRAIN_LEECH.pages.INITIAL.options.(\w+)", host)
            require(len(branches) == 2, f"{seat} did not finish both event visits")
            if args.scenario != "brainAuto":
                require(branches == ["SHARE_KNOWLEDGE", "RIP"], f"{seat} missed one of the two branches")
        require("Event waiting " not in host, "A Brain Leech handler stalled")
    else:
        match(r"using potion POWER_POTION", host)
        require(len(re.findall(r"Choice \d+ FromChooseACardScreen:", host)) >= args.mates + 1,
                "Toolbox or Power Potion did not receive a result")
    if args.scenario in {"choiceAuto", "brain", "brainAuto"}:
        require(not assisted, "Normal play recorded a manual answer")
        return
    for role, log in logs.items():
        if role.startswith("client"):
            require("LAB help guest read-only" in log and "Card help available" not in log, "Guest control leak")
    displayed = re.findall(r"LAB help UI player=(\d+) id=(\d+) source=(\w*) cards=(\d+) optional=(\w+)", host)
    if brain:
        require(len(displayed) == 2 * args.mates, "Missing an event prompt")
        require("LAB help invalidated changed offer" in host, "The stale button was not invalidated")
        for seat in seats:
            require(any(s == seat and source == "BRAIN_LEECH" and count == "5" and skip == "False"
                        for s, _, source, count, skip in displayed), "Mandatory 1-of-5 grid was not offered")
    else:
        donor = 1 if args.humans == 1 else 1001
        match(rf"Player {donor} using potion POWER_POTION", host)
        require(sum(x[2:] == ("TOOLBOX", "3", "False") for x in displayed) == args.mates,
                "Unexpected Toolbox prompt")
        require(any(x[2:] == ("POWER_POTION", "3", "True") for x in displayed), "Missing potion skip")
    expired = re.findall(r"LAB help expired id=(\d+) player=(\d+) clicked=(\w+)", host)
    clicked = str(args.scenario != "choiceRecover")
    require(sorted(expired) == sorted((i, s, clicked) for s, i, *_ in displayed), "Stale choice or duplicate answer")
    if args.scenario == "choiceRecover":
        require(not assisted and " assisted player=" not in host, "Browsing F8 took over a recovered choice")
    else:
        require(len(displayed) == len(assisted), "Not exactly one F8 record for each intervention")
        require(all(n["Kind"] == (2 if brain else 3) for n in assisted), "Wrong journal page")
        for seat, choice, *_ in displayed:
            pattern = rf"Choice {choice} [^\r\n]+ assisted player={seat}\b"
            require(len(re.findall(pattern, host)) == 1, "No matching answer or duplicate submission")
    require("Inference exhausted" not in host, "Expected a host response or model recovery before exhaustion")
    print(f"Verified {len(displayed)} delayed card prompts, {len(assisted)} one-shot host answers")


def verify_settings(args, host, logs, entries):
    if args.scenario == "potionResume":
        require(args.resume and "load" in logs, "Resume the potionKeep fixture with -Mode load")
        seat = match(r"LAB potion verified seat=(\d+) bot=True foul=0", host)[1]
        require(host.count(f"Player {seat} discarding potion FOUL_POTION") == 3 and
                f"Player {seat} using potion FOUL_POTION" not in host, "Wrong treatment of restored bottles")
        require(sum(str(n["Id"]) == seat and n["Turn"] > 0 and '"log.autoDiscard"' in (n.get("Payload") or "")
                    for n in entries) == 3, "Restored inventory changes missing from combat history")
        return
    if args.scenario in {"potions", "potionKeep"}:
        keep = args.scenario == "potionKeep"
        match(rf"LAB potion UI ok rules={1 if keep else 3} ", host)
        require(not re.search(r"\bTurn \d+ potion FOUL_POTION\b", host),
                "Bot tried to use a protected potion")
        require(not any('"log.discardFailed"' in (n.get("Payload") or "") for n in entries), "Potion discard failed")
        for role, log in logs.items():
            seats = re.findall(r"LAB potion verified seat=(\d+) bot=True foul=(\d+)", log)
            require(len(seats) == args.mates and all(int(n) == (3 if keep else 0) for _, n in seats),
                    f"{role} incorrect AI inventories")
            require(len(re.findall(rf"LAB potion verified seat=\d+ bot=False foul={0 if keep else 1}", log)) == args.humans,
                    f"{role} wrong human inventories")
            for seat, _ in seats:
                require(not re.search(rf"Player {seat} using potion FOUL_POTION\b", log),
                        f"{role} used a protected potion")
                if keep:
                    require(f"Player {seat} discarding potion FOUL_POTION" not in log,
                            f"{role} discarded a kept potion")
                    continue
                match(rf"LAB potion rewards ok seat={seat}", log)
                match(rf"LAB potion combat gift seat={seat}", log)
                require(log.count(f"Player {seat} discarding potion FIRE_POTION") == 1, f"{role} starting potion not discarded")
                require(log.count(f"Player {seat} discarding potion FOUL_POTION") == 3, f"{role} expected three discards")
        if not keep:
            match(r"LAB potion shop filtered", host)
            for seat, _ in seats:
                match(rf"LAB potion shop stocked seat={seat} price=\d+", host)
                notes = [n for n in entries if str(n["Id"]) == seat]
                for key, count in (("log.skipPotion", 1), ("log.forcedPotion", 1), ("log.autoDiscard", 4)):
                    selected = [n for n in notes if f'"{key}"' in (n.get("Payload") or "")]
                    require(len(selected) == count, f"{seat} {key} did not match confirmed actions")
                    if key == "log.autoDiscard":
                        require(sum(n["Turn"] > 0 for n in selected) == 1, "Combat discard appeared on the wrong F8 page")
    if args.scenario == "weights":
        for floor in range(1, min(4, args.floors)):
            match(rf"LAB reward verified floor={floor} player=\d+ offered=\d+ index=", host)
        if args.floors >= 4 and not args.fallback:
            match(r"LAB reward bias applied cards=[1-9]", host)
    if args.scenario in {"settings", "weights"} and "local" in logs:
        require("LAB settings menu pass" in host, "Did not test preferences through main menu")
        groups = 10 if args.build == "v0.115.0" else 9
        match(rf"LAB settings cards groups={groups} multi=\w+", host)
    if args.scenario in {"timeout", "timeoutFast", "timeoutLoad"}:
        require(args.floors == 5, "Run all four timeout fixture events")
        for seat in re.findall(r"Controlling \w+ AI=(\d+)", host):
            for floor in (1, 3):
                for role, log in logs.items():
                    require(log.count(f"LAB timeout bubble floor={floor} player={seat} ") == 1,
                            f"{role} missing or replayed timeout bubble")
                    require(log.count(f"LAB F8 verified floor={floor} player={seat}") == 1,
                            f"{role} F8 did not display the timeout")
                records = [n for n in entries if n["Floor"] == floor and str(n["Id"]) == seat]
                require(sum('"timeout.follow"' in (n.get("Payload") or "") for n in records) == 1,
                        "Timeout missing or duplicated in F8")
                require(sum('"vote.timeoutFollow"' in (n.get("Payload") or "") for n in records)
                        == (2 if floor == 1 else 1), "Timeout did not follow the host's pages")
            choices = re.findall(rf"Event COLOSSAL_FLOWER player={seat} .* -> (\S+) compatibility=inference-timeout", host)
            match(rf"Event JUNGLE_MAZE_ADVENTURE player={seat} .*JOIN_FORCES compatibility=inference-timeout", host)
            require(choices == re.findall(r"LAB human floor=1 event=COLOSSAL_FLOWER option=(\S+)", host)
                    and len(choices) == 2 and choices[0].endswith("REACH_DEEPER_1")
                    and choices[1].endswith("EXTRACT_CURRENT_PRIZE_2"), "Repeated or missed an HP payment")
        for floor in (1, 3):
            require(host.count(f"LAB exhausted floor={floor} retries=3") == args.mates, "Incorrect retry budget")
        for floor, retries in ((2, 0), (4, 2)):
            require(host.count(f"LAB recovered floor={floor} retries={retries}") == args.mates, "Model did not restart")
        for attempt, ms, count in ((1, 5000, 3), (2, 10000, 3), (3, 20000, 2)):
            pattern = rf"Inference retry {attempt}/3 role=\w+ kind=Event stage=(?:load|score) timeoutMs={ms}\b"
            require(len(re.findall(pattern, host)) == count * args.mates, "Wrong timeout sequence")
        if args.scenario == "timeoutLoad":
            require(host.count("kind=Event stage=load") == 3 * args.mates, "Load timer did not retry")
    if args.scenario == "retryRooms":
        require(args.floors == 6, "Run the five-room fixture")
        for kind in ("Shop", "Map", "Rest", "CardSelect", "Treasure", "Event", "CardReward"):
            match(rf"LAB rooms kind={kind} retries=1 exhausted=False", host)
        exhausted = match(r"LAB rooms kind=Combat retries=3 exhausted=True", host)
        match(r"SpireNet (PlayCard|EndTurn|UsePotion)", host[exhausted.end():])
        for role, log in logs.items():
            require("LAB timeout bubble floor=5" in log and "LAB F8 verified floor=5" in log,
                    f"Missing combat timeout on {role}")
        require(any(n["Kind"] == 3 and '"timeout.rules"' in (n.get("Payload") or "") for n in entries),
                "Combat timeout missing from battle page")
    if args.scenario in {"remember", "reopen"}:
        visible = 2 if args.build == "v0.115.0" else 1
        match(rf"LAB preferences across runs shown={visible} saved=2", host)
        match(r"routes=FollowHost sharedEvents=Independent", host)
    if args.scenario in {"yield", "courtesy", "remember", "reopen"}:
        for floor in range(1, args.floors):
            taken = set()
            for log in logs.values():
                index = match(rf"LAB reserved floor={floor} player=\d+ index=(skip|\d+)", log)[1]
                if index != "skip":
                    taken.add(index)
            chunks = host.split(f"Floor {floor}: TreasureRoom")
            require(len(chunks) == args.mates + 1, f"Wrong number of treasure entrances {floor}")
            interval = chunks[-1].split(f"Floor {floor + 1}:")[0]
            voted = re.findall(r"Treasure vote player=(\d+) index=(\d+) ", interval)
            yielded = re.findall(r"Treasure yield player=(\d+) ", interval)
            require(len({s for s, _ in voted} | set(yielded)) == len(voted) + len(yielded) == args.mates,
                    f"Missing or repeated AI vote on floor {floor}")
            require(not any(index in taken for _, index in voted), "AI contested a reserved relic")
            require(len(yielded) == (args.mates if args.scenario == "yield" and taken else 0),
                    "AI did not skip only when all relics were taken")
        require(sum('"chest.yield"' in (n.get("Payload") or "") for n in entries)
                == host.count("Treasure yield player="), "Skipped chest not recorded")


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


def verify_smart(args, host, logs, seats):
    if args.scenario in {"wait", "replan"}:
        first = match(r"LAB wait (\d+) Human at=(\d+)", host)
        released = match(rf"LAB wait {first[1]} None at=(\d+)", host[first.end():])
        delay = int(released[1]) - int(first[2])
        for log in logs.values():
            match(r"LAB timing status 智能配合 +· +等待真人出牌", log)
        if args.model == "universal":
            match(r"LAB joint at=\d+ humanPlays=0 actors=\d+ first=PlayCard human=True", host[:first.start()])
        if args.scenario == "wait":
            require(4980 <= delay <= 5500, f"Incorrect smart delay: {delay} ms")
            require("LAB smart " not in host[first.start():first.end()+released.start()], "Submitted during wait")
            match(r"LAB smart \d+ PlayCardAction donorEnded=False", host[first.end()+released.end():])
            # The fixture withholds human input only in round one. Later
            # rounds and completed human plays can legitimately start new waits.
            human = match(r"Player (?:1|1001|1002) playing card ", host)
            quiet = host[:human.start()]
            for seat in seats:
                starts = re.findall(rf"LAB wait {seat} Human at=(\d+)", quiet)
                require(len(starts) == 1, f"Unexpected wait count for {seat} before first human play")
                end = match(rf"LAB wait {seat} None at=(\d+)", quiet)
                require(4980 <= int(end[1]) - int(first[2]) <= 5500, f"Unshared deadline for {seat}")
            match(r"LAB smart \d+ PlayCardAction donorEnded=False", quiet)
        else:
            match(r"LAB human boost FLANKING", next(log for log in logs.values() if "LAB human boost" in log))
            match(r"LAB smart \d+ PlayCardAction donorEnded=False .*flank=True", host[first.end():])
            if args.model == "universal":
                match(r"LAB joint at=\d+ humanPlays=1 ", host[first.end():])
        print(f"Smart {args.scenario}, observed {delay} ms from waiting to release")
        return
    if args.scenario not in {"boost", "vuln", "combo", "miss", "plain", "priority", "retake"}:
        return
    decisions = re.findall(r"LAB smart (\d+) (\w+) donorEnded=(\w+) pending=(\d+) flank=(\w+) vuln=(\w+)", host)
    require(decisions and decisions[0][1] == "policy", "No first-turn AI decision")
    if args.scenario == "retake":
        cut = match(r"LAB human resumed", host).end()
        boost = match(r"LAB human boost FLANKING", host).start()
        require(cut < boost and "LAB smart " not in host[cut:boost], "Voluntary decision while waiting after a human undo")
        match(r"LAB smart \d+ PlayCardAction donorEnded=True", host[:cut])
        match(r"LAB smart \d+ PlayCardAction donorEnded=False .*flank=True", host[boost:])
        for log in logs.values():
            require(len(re.findall(r"LAB timing status 智能配合 +· +等待真人出牌", log)) >= 2,
                    "Smart wait not visible after human undo")
        return
    if args.scenario == "priority":
        require(int(decisions[0][0]) == seats[1] and decisions[0][3] != "0",
                "The strongest ready provider should lead, breaking ties in seat order")
        require({int(row[0]) for row in decisions} == set(seats), "A provider remained blocked")
    if args.scenario in {"boost", "vuln", "combo", "miss"}:
        for role, log in logs.items():
            match(r"LAB timing status 智能配合 +· +等待真人出牌", log)
        if args.scenario == "miss":
            require(all(row[2] == "True" for row in decisions), "Early action before donor ended without a boost")
        elif args.scenario == "vuln":
            require(decisions[0][5] == "True", "Did not wait for Vulnerable")
        else:
            require(decisions[0][4] == "True", "Did not wait for Flanking")
        if args.scenario == "combo":
            require(decisions[0][5] == "True", "Weaker boost missing in combo fixture")
            match(r"LAB human boost BEAM_CELL", next(log for log in logs.values() if "LAB human boost" in log))
    if args.scenario != "priority":
        for seat in seats:
            rows = [r for r in decisions if int(r[0]) == seat]
            require(rows and rows[0][1] == "policy", f"Missing model decision for {seat}")
            first_play = next((r for r in rows if r[1] == "PlayCardAction"), None)
            require(first_play, f"No first-turn card played by {seat}")
            if args.scenario == "miss":
                require(int(first_play[3]) == args.humans - 1, "Waited for a human with no relevant card")
            else:
                require(first_play[2] == "False", "Waited for donor to end unnecessarily")
    print(f"Smart timing checked {len(decisions)} first-turn decisions/submissions, first={decisions[0]}")


def verify_timing(args, host, logs, journal):
    seats = sorted(int(i) for i in re.findall(r"Controlling \w+ AI=(\d+)\b", host))
    require(len(set(seats)) == args.mates, "Missing controlled AI")
    expected = set({"after": seats, "mixed": seats[:1], "lateSmart": seats[:1], "varied": seats[1:2]}.get(args.timing, []))
    smart = set({"smart": seats, "lateSmart": seats[1:], "varied": seats[:1]}.get(args.timing, []))
    require(set(journal.get("AfterHumans", [])) == expected, "Timing missing from sidecar")
    require(set(journal.get("Smart", [])) == smart, "Smart timing missing from sidecar")
    require(all(n["Kind"] in (2, 3) for n in journal["Records"]), "Transient status leaked into journal")
    require("skipping smart timing" not in host, "Timing failed to read combat state")
    for role, log in logs.items():
        for seat in seats:
            mode = "AfterHumans" if seat in expected else "Smart" if seat in smart else "Immediate"
            match(rf"LAB timing {seat} mode={mode}\b", log)
        if args.scenario == "timing":
            match(r"LAB timing status AI 后打 +· +等待真人结束回合", log)
    verify_smart(args, host, logs, seats)
    if args.scenario == "lateboost":
        potion = match(r"LAB late potion energy=\d+ hand=\d+", host)
        resumed = match(r"Turn 4 resumed player=\d+: 攻击获得增伤", host)
        require(potion.start() < resumed.start() and host.count("Turn 4 resumed") == 1, "Unstable damage recheck")
        match(r"LAB smart \d+ policy donorEnded=False .*vuln=True", host[resumed.end():])
        require(any("撤销结束回合" in n["Text"] and "攻击获得增伤" in n["Text"] for n in journal["Records"]),
                "No damage recheck in journal")
    if args.scenario in {"gift", "energy"}:
        match(r"LAB gift \w+ recipientEnded=True", host)
        match(r"Turn 1 resumed player=\d+", host)
        require(any("撤销结束回合" in note["Text"] for note in journal["Records"]), "Missing successful undo note")
    if args.scenario == "closing":
        match(r"LAB gift BLADE_SYMPHONY recipientEnded=True", host)
        match(r"Turn 2 (play|end)", host)
        require("Turn 1 resumed" not in host and "UndoEndPlayerTurnAction" not in host, "Reopened a closed turn")
        require(not any("撤销结束回合" in n["Text"] for n in journal["Records"]), "False undo in combat history")
    if args.scenario == "tutor":
        match(r"LAB gift TUTOR recipientEnded=False", host)
        choice = match(r"Choice \d+ FromCombatPile", host)
        first = match(r"LAB gate \d+ pending=\d+ policy", host)
        require(choice.start() < first.start(), "Required choice did not resolve before voluntary play")
        if args.timing == "smart":
            wait = match(r"LAB timing status 智能配合 +· +等待真人出牌", host)
            require(wait.start() < choice.start(), "Smart timing wasn't waiting during mandatory choice")
        else:
            require(not re.search(r"LAB gate \d+ pending=[1-3]", host), "Acted while donor pending")
    if args.scenario == "relay":
        recipient = seats[1]
        match(rf"LAB ally energy target={recipient}\b", host)
        match(rf"Turn 1 resumed player={recipient}\b", host)
        require(any(n["Id"] == recipient and "撤销结束回合" in n["Text"] for n in journal["Records"]),
                "AI-to-AI support did not reopen the correct seat")
    if args.scenario != "timing":
        return
    match(r"LAB human resumed", host)
    actions = re.findall(r"LAB gate (\d+) pending=(\d+) (\w+)", host)
    for seat in set(seats):
        rows = [(int(n), action) for i, n, action in actions if int(i) == seat]
        require(any(a == "PlayCardAction" for _, a in rows), f"Seat {seat} never played")
        if seat in expected:
            require(all(n == 0 for n, _ in rows), f"Seat {seat} acted before the last human")
            require(any(a == "policy" for _, a in rows) or args.fallback, f"No policy calls for {seat}")
        else:
            require(any(n > 0 and a == "PlayCardAction" for n, a in rows), f"Early seat {seat} did not act early")
    print(f"Verified human undo, {len(actions)} decision/submission checks, {len(expected)} late AI")


def check(args):
    logs = {p.stem: p.read_text("utf-8", errors="replace") for p in args.logs.glob("*.log")}
    require(len(logs) == args.humans, "Missing game log")
    host = next(log for role, log in logs.items() if not role.startswith("client"))
    observed = set()
    for role, log in logs.items():
        if args.build:
            assembly = {"v0.111.1": "SpireMate", "v0.115.0": "SpireMateBeta"}[args.build]
            version = json.loads((Path(__file__).resolve().parents[1] / "SpireMate.json").read_text("utf-8"))["version"]
            loaded = re.findall(r"\[SpireMate\] Loaded ([^\r\n]+)", log)
            require(loaded == [f"{version}.0 for {args.build} ({assembly})"],
                    f"{role} wrong or duplicate mod initialization: {loaded}")
        if role.startswith("client"):
            require("[SpireMate] Controlling " not in log, f"{role} took control of an AI seat")
            require("SpireNet ready:" not in log, f"{role} loaded a policy")
        if args.model:
            match(rf"LAB run model={args.model.title()}\b", log)
        errors = re.findall(r"^.*(?:\[ERROR\]|\w+Exception:|Unidentified prompt|[Cc]hecksum mismatch|[Dd]ivergence detected|[Dd]esync detected).*", log, re.M)
        require(not errors, f"{role} errors: {errors[:2]}")
        goal = str(args.floors)
        if args.scenario == "journey":
            goal = match(r"LAB VICTORY reached final room after (\d+) floors, act=2", log)[1]
        final = match(rf"LAB PASS {role} {goal} (seats={args.mates + args.humans} [^\r\n]+)", log)
        if args.human:
            require(final[1].startswith(f"seats={args.mates + args.humans} {args.human} hp="),
                    f"{role} wrong human character")
        records = match(r"LAB log (\d+) digest=(\w+) names=([^\r\n]+)", log)
        require(len(records[3].split(",")) == args.mates, f"{role} lost AI seats")
        observed.add((final[1], records.groups()))
        if args.scenario == "resumeAlerts":
            require(args.resume is not None and "load" in logs, "Resume the timeout fixture with -Mode load")
            match(rf"LAB timeout history restored={2 * args.mates} popups=0", log)
        if args.scenario == "language":
            match(r"LAB language playback pass (?:ja|en|zh) seat=\d+ action=\d+", log)
            if role == "local":
                match(r"LAB language menu pass ", log)
            for ui, verb in (("zh", "打出"), ("ja", "カードを使用"), ("en", "Play")):
                match(rf"LAB translated game=\w+ ui={ui} id=\d+ {verb}", log)
        if args.scenario == "fool":
            match(r"LAB Fool status 可用箭矢 \d+ / [1-9]\d* +· +旋律 [1-3] / 3", log)
        if args.scenario == "rooms" and args.floors >= 6:
            for page in range(4):
                require(f"LAB page {page} bounds=" in log, f"{role} missing viewer page {page}")
            require("LAB review completed" in log, f"{role} could not review battle actions")
        if args.scenario == "rolls":
            require(log.count("LAB proactive vote") == args.floors - 1, f"{role} missing proactive vote")
            require(log.count("LAB contest ") == args.floors - 1, f"{role} did not contest")
    require(len(observed) == 1, "Clients disagree on end state or journal")
    verify_party(args, host)
    if args.bot:
        count = 6 if args.build == "v0.115.0" else 5
        seats = re.findall(rf"LAB seat (\d+) name=\S+ role=(\w+) choices={count}\b", host)
        require(len(seats) == args.mates and seats[0][1] == args.bot, "Wrong AI roster or character menu")
        for seat, character in seats:
            match(rf"Controlling {character} AI={seat}\b", host)
            if character == "FOOL" and not args.fallback and args.model != "universal":
                require("SpireNet ready: FOOL" in host, "Fool did not use its own policy")
    if args.humans > 1 and "load" not in logs:
        require("LAB bound loopback" in host, "Loopback binding not confirmed")
    if args.fallback:
        require("Using fallback:" in host, "Fallback was not exercised")
    else:
        require("Using fallback:" not in host, "Unexpected inference error")
    sidecar = list((args.logs / "profile-1").glob("**/SpireMate/history/*.json"))
    require(len(sidecar) == 1, "Missing history snapshot")
    journal = json.loads(sidecar[0].read_text("utf-8-sig"))
    if args.model:
        require(journal["Model"] == args.model.title(), "Model missing from history")
        models = set(re.findall(r"SpireNet ready: (\w+)", host))
        require(all((m == "UNIVERSAL") == (args.model == "universal") for m in models),
                f"Run mixed different policies: {models}")
        if not args.fallback and args.floors >= 3 and not args.resume:
            require(models, "Expected at least one policy evaluation")
    if args.timing:
        verify_timing(args, host, logs, journal)
    entries = journal["Records"]
    verify_queen(args, host, logs, entries)
    verify_play_pause(args, host, logs)
    verify_card_help(args, host, logs, entries)
    verify_settings(args, host, logs, entries)
    if args.scenario == "language":
        structured = [n["Payload"] for n in entries if n.get("Payload")]
        require(structured and all(len(t.encode("utf8")) <= 1023 for t in structured), "Invalid localization payload")
        require(any('"log.play"' in t for t in structured), "No translated card play")
        require(any('"map.vote"' in t for t in structured), "No translated map vote")
    count, checksum, names = next(iter(observed))[1]
    require(len(entries) == int(count) and digest(entries) == checksum, "History incomplete at vanilla checkpoint")
    if args.scenario in {"rolls", "early", "shortage", "empty"}:
        verify_chests(args, host, logs, entries)
    if args.scenario == "eventcompat":
        verify_events(args, host, logs, entries)
    if "load" in logs:
        initial = match(r"LAB ready to load \d+ history=(\d+) digest=(\w+)", host)
        require(digest(entries[:int(initial[1])]) == initial[2], "Earlier journal was lost during resume")
        if args.resume:
            old = list((args.resume / "profile-1").glob("**/SpireMate/history/*.json"))
            require(len(old) == 1, "Missing original save history")
            before = json.loads(old[0].read_text("utf-8-sig"))
            if args.model:
                require(journal["Model"] == before.get("Model", "Classic"), "Run model changed on resume")
            require(journal["Names"] == before["Names"] and
                    set(journal.get("AfterHumans", [])) == set(before.get("AfterHumans", [])) and
                    set(journal.get("Smart", [])) == set(before.get("Smart", [])),
                    "AI names or timing changed during resume")
            require(len(before["Records"]) == int(initial[1]) and
                    entries[:len(before["Records"])] == before["Records"], "Stored journal did not survive load")
    if args.scenario == "removal":
        for text in (("商店  卡牌移除服务", "商店  移除卡牌"), "选择移除", "移除卡牌  "):
            require(sum(n["Text"].startswith(text) for n in entries) == args.mates, "Missing removal journal entry")
    if args.scenario == "delayed":
        require("LAB early map request" in host, "Did not exercise early map input")
        require("LAB rewards before departure" in host, "AI did not finish rewards before leaving")
    if args.scenario == "ally":
        require("LAB ally energy target=" in host, "No multiplayer card played")
    if args.scenario == "fool":
        match(r"Turn \d+ play (WAH_|KI_|CHO_)", host)
    print(f"Verified {args.scenario}, {len(logs)} game process(es), {args.mates} AI, {count} journal records, digest {checksum}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", type=Path)
    parser.add_argument("scenario")
    parser.add_argument("humans", type=int)
    parser.add_argument("mates", type=int)
    parser.add_argument("floors", type=int)
    parser.add_argument("--fallback", action="store_true")
    parser.add_argument("--human")
    parser.add_argument("--bot")
    parser.add_argument("--model", choices=["classic", "universal"])
    parser.add_argument("--timing", choices=["now", "after", "mixed", "smart", "varied", "lateSmart"])
    parser.add_argument("--resume", type=Path)
    parser.add_argument("--build")
    parser.add_argument("--baseline", type=Path, help="Optional reference rolls profile directory for early votes")
    check(parser.parse_args())

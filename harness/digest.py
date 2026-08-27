#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""digest.py — rend lisible le flux `stream-json` d'un tour du harness.

Pourquoi ce fichier existe : avec `claude -p` seul, le CLI n'imprime que son
message final. Au tour 3 de la première session (29/07/2026) le log faisait
29 octets — « Error: Reached max turns (30) » — alors que l'agent avait fait
tout le travail de la tâche A2 sans le commiter. Impossible de savoir où il
en était : il a fallu reconstituer depuis `git status`.

Le flux `--output-format stream-json --verbose` contient au contraire chaque
appel d'outil et une ligne `result` avec le motif d'arrêt. La boucle le garde
brut (`turn-N.jsonl`, qui grossit en direct — on peut l'inspecter pendant le
tour) et en tire ce digest lisible (`turn-N.log`), plus une dernière ligne
machine `HARNESS_RESULT …` que `loop.sh` relit pour décider.

Usage : python harness/digest.py <turn-N.jsonl> [turn-N.err]
"""
import json
import sys
from collections import Counter

# Un argument d'outil parlant en une ligne : ce qu'on veut relire six mois plus
# tard, c'est « quel fichier » ou « quelle commande », pas le JSON complet.
ARG_KEYS = ("command", "file_path", "pattern", "path", "prompt", "skill", "url")


def short(value, limit=140):
    text = " ".join(str(value).split())
    return text if len(text) <= limit else text[: limit - 1] + "…"


def tool_args(payload):
    if not isinstance(payload, dict):
        return ""
    for key in ARG_KEYS:
        if key in payload:
            return short(payload[key])
    return short(json.dumps(payload, ensure_ascii=False))


def main():
    if len(sys.argv) < 2:
        print("usage: digest.py <turn-N.jsonl> [turn-N.err]", file=sys.stderr)
        return 2
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except AttributeError:  # python < 3.7 : on fait sans
        pass

    tools = Counter()
    result = {}
    lines = 0

    # Un même événement `system` se répète parfois des centaines de fois de
    # suite (mesuré le 31/07/2026 : 231 lignes « thinking_tokens » sur les 308
    # d'un tour, soit 75 % du digest — le travail réel était noyé dedans). On
    # garde la PREMIÈRE, qui est le signe de vie, et on résume les suivantes en
    # une ligne : rien n'est perdu du compte, la trace redevient lisible.
    state = {"sub": None, "run": 0}

    def flush_system():
        if state["run"] > 1:
            print("·  … {} ×{} d'affilée".format(state["sub"], state["run"]))
        state["sub"], state["run"] = None, 0

    with open(sys.argv[1], encoding="utf-8", errors="replace") as stream:
        for raw in stream:
            raw = raw.strip()
            if not raw:
                continue
            lines += 1
            try:
                event = json.loads(raw)
            except ValueError:
                # Le CLI peut mourir en imprimant du texte brut au milieu du
                # flux (« API Error: 529 … ») : on le laisse passer tel quel,
                # c'est précisément la ligne qu'on cherchera.
                flush_system()
                print("!  " + short(raw, 300))
                continue

            kind = event.get("type")
            if kind == "system":
                sub = short(event.get("subtype", ""), 60)
                if sub == state["sub"]:
                    state["run"] += 1
                    continue
                flush_system()
                print("·  système : " + sub)
                state["sub"], state["run"] = sub, 1
                continue

            flush_system()
            if kind == "assistant":
                for block in event.get("message", {}).get("content", []) or []:
                    if block.get("type") == "text":
                        text = block.get("text", "").strip()
                        if text:
                            print("   " + short(text, 400))
                    elif block.get("type") == "tool_use":
                        name = block.get("name", "?")
                        tools[name] += 1
                        print("→  {} : {}".format(name, tool_args(block.get("input"))))
            elif kind == "user":
                for block in event.get("message", {}).get("content", []) or []:
                    if block.get("type") == "tool_result":
                        flag = "erreur" if block.get("is_error") else "ok"
                        body = block.get("content")
                        if isinstance(body, list):
                            body = " ".join(
                                part.get("text", "") for part in body if isinstance(part, dict)
                            )
                        print("←  {} · {}".format(flag, short(body, 200)))
            elif kind == "result":
                result = event
            else:
                # Types inconnus (p. ex. `rate_limit_event`) : on les montre au
                # lieu de les jeter — c'est exactement le genre de signal qu'on
                # cherche quand un tour se comporte mal.
                print("·  {} : {}".format(kind, short(json.dumps(event, ensure_ascii=False), 200)))

    flush_system()   # une série d'événements système en toute fin de flux
    print("─" * 60)
    if tools:
        print("outils : " + ", ".join("{}×{}".format(n, c) for n, c in tools.most_common()))
    if result:
        text = (result.get("result") or "").strip()
        if text:
            print("réponse finale :")
            print(short(text, 2000))
    else:
        print("⚠ aucune ligne `result` : le CLI est mort avant la fin du tour "
              "({} événement(s) reçu(s)).".format(lines))

    if len(sys.argv) > 2:
        try:
            with open(sys.argv[2], encoding="utf-8", errors="replace") as err:
                content = err.read().strip()
            if content:
                print("stderr :")
                print(short(content, 1000))
        except OSError:
            pass

    # Ligne machine — `loop.sh` la relit (motif d'arrêt, tours consommés).
    # subtype : success | error_max_turns | error_during_execution | (vide si mort)
    print("HARNESS_RESULT subtype={} is_error={} num_turns={} duration_ms={} cost_usd={} session={}".format(
        result.get("subtype", "aucun"),
        result.get("is_error", "?"),
        result.get("num_turns", "?"),
        result.get("duration_ms", "?"),
        result.get("total_cost_usd", "?"),
        result.get("session_id", "?"),
    ))
    return 0


if __name__ == "__main__":
    sys.exit(main())

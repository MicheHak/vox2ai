#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""digest.py — rend lisibles les flux JSONL Claude et Codex d'un tour.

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
        python harness/digest.py --reponse <turn-N.jsonl>

`--reponse` rend la RÉPONSE FINALE de l'agent, intacte. Le digest, lui, écrase
les retours à la ligne et tronque à 2000 caractères : c'est ce qu'on veut pour
relire un tour, jamais pour relayer un rapport d'examen — une liste numérotée de
retouches y devient un paragraphe illisible, et c'est cette liste que le tour
suivant doit corriger.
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


def final_text(path):
    """Le texte de la ligne `result`, ou à défaut le dernier message de l'agent.

    Le repli compte : quand le CLI meurt sans écrire sa ligne `result`, le
    dernier bloc `text` est tout ce qui reste — et il porte souvent le verdict.
    """
    result, last = None, ""
    with open(path, encoding="utf-8", errors="replace") as stream:
        for raw in stream:
            raw = raw.strip()
            if not raw:
                continue
            try:
                event = json.loads(raw)
            except ValueError:
                continue
            if event.get("type") == "result":
                result = event
            elif event.get("type") == "assistant":
                for block in event.get("message", {}).get("content", []) or []:
                    if block.get("type") == "text" and block.get("text", "").strip():
                        last = block["text"].strip()
            elif event.get("type") == "item.completed":
                item = event.get("item", {}) or {}
                if item.get("type") == "agent_message" and item.get("text", "").strip():
                    last = item["text"].strip()
    if result and (result.get("result") or "").strip():
        return result["result"].strip()
    return last


def main():
    if len(sys.argv) < 2:
        print("usage: digest.py <turn-N.jsonl> [turn-N.err]", file=sys.stderr)
        return 2
    if sys.argv[1] == "--reponse":
        if len(sys.argv) < 3:
            print("usage: digest.py --reponse <turn-N.jsonl>", file=sys.stderr)
            return 2
        try:
            sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        except AttributeError:
            pass
        try:
            text = final_text(sys.argv[2])
        except OSError:
            return 1
        if not text:
            return 1
        print(text)
        return 0
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except AttributeError:  # python < 3.7 : on fait sans
        pass

    tools = Counter()
    result = {}
    provider = ""
    session = ""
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
            if kind == "thread.started":
                provider = "openai"
                session = event.get("thread_id", session)
                print("·  Codex : thread {}".format(short(session, 60)))
                continue
            if kind == "system":
                provider = provider or "anthropic"
                session = event.get("session_id", session)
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
                provider = provider or "anthropic"
                session = event.get("session_id", session)
            elif kind in ("item.started", "item.updated", "item.completed"):
                item = event.get("item", {}) or {}
                itype = item.get("type", "item")
                if kind == "item.completed" and itype == "agent_message":
                    text = item.get("text", "").strip()
                    if text:
                        print("   " + short(text, 400))
                elif kind == "item.completed" and itype == "command_execution":
                    tools["command"] += 1
                    print("→  command : {}".format(short(item.get("command", ""), 200)))
                elif kind == "item.completed" and itype == "file_change":
                    tools["file_change"] += 1
                    print("→  file_change : {}".format(short(item, 200)))
                elif kind == "item.completed" and itype not in ("reasoning",):
                    print("·  {} : {}".format(itype, short(item, 200)))
            elif kind == "turn.completed":
                provider = "openai"
                result = {
                    "subtype": "success",
                    "is_error": False,
                    "num_turns": 1,
                    "duration_ms": "?",
                    "total_cost_usd": "?",
                    "session_id": session,
                    "usage": event.get("usage", {}) or {},
                }
            elif kind == "turn.failed":
                provider = "openai"
                result = {
                    "subtype": "error_during_execution",
                    "is_error": True,
                    "num_turns": 1,
                    "duration_ms": "?",
                    "total_cost_usd": "?",
                    "session_id": session,
                    "usage": event.get("usage", {}) or {},
                }
                print("!  tour Codex en échec : " + short(event, 300))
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
    usage = result.get("usage", {}) or {}
    input_tokens = usage.get("input_tokens", "?")
    cached_tokens = usage.get("cached_input_tokens",
                              (usage.get("input_tokens_details", {}) or {}).get("cached_tokens", "?"))
    output_tokens = usage.get("output_tokens", "?")
    total_tokens = usage.get("total_tokens", "?")
    if total_tokens == "?" and isinstance(input_tokens, int) and isinstance(output_tokens, int):
        total_tokens = input_tokens + output_tokens
    print("HARNESS_RESULT subtype={} is_error={} num_turns={} duration_ms={} cost_usd={} session={} provider={} input_tokens={} cached_tokens={} output_tokens={} total_tokens={}".format(
        result.get("subtype", "aucun"),
        result.get("is_error", "?"),
        result.get("num_turns", "?"),
        result.get("duration_ms", "?"),
        result.get("total_cost_usd", "?"),
        result.get("session_id", session or "?"),
        provider or "?",
        input_tokens,
        cached_tokens,
        output_tokens,
        total_tokens,
    ))
    return 0


if __name__ == "__main__":
    sys.exit(main())

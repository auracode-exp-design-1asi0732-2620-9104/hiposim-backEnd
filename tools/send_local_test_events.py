#!/usr/bin/env python3
"""Sends a fixed set of TEST usage events to a LOCAL API, to check EXP2 end to end (POST /api/events -> table ->
export -> KPIs). These are not experiment data and their results must not be reported as such.

It only accepts a URL of this computer. It cannot know which database that API uses, so run it only when the local
API points to a throwaway database, never with the Render DATABASE_URL. Every session id starts with "localtest-".

    python tools/send_local_test_events.py --url http://127.0.0.1:5050

The server stamps each event with its own time, so the script prints the median time to the first completed
simulation that the KPI calculator should obtain, worked out from the times the API answered with. The expected
counts of the scenario are in docs/exp2-events-and-kpis.md (section 2.3), for an empty table.
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import statistics
import sys
import time
import urllib.parse
import urllib.request
import uuid
from typing import Callable, Sequence

LOCAL_HOSTS = ("localhost", "127.0.0.1", "::1")
SESSION_PREFIX = "localtest-"
COMPLETED = "simulation_completed"
PROPERTIES = {"termYears": 20, "graceType": "none", "goodPayerBonus": True}

# (session, source, steps). A number is a pause in seconds, a text is the name of an event.
# M2 does what the app does after "Nueva simulación": one simulation_started and several simulation_completed.
SCENARIO = (
    ("L1", "landing", ("page_viewed", 3.0, "simulation_started", COMPLETED, "contact_message_sent")),
    ("L2", "landing", ("page_viewed", "simulation_started")),
    ("L3", "landing", ("page_viewed",)),
    ("M1", "mobile", ("app_opened", "simulation_started", 1.0, COMPLETED, "pdf_exported", "lead_sent")),
    ("M2", "mobile", ("app_opened", "simulation_started", 2.0, COMPLETED, COMPLETED, COMPLETED)),
    ("M3", "mobile", ("app_opened", "simulation_started")),
)


def local_url(text: str) -> str:
    """Returns the base URL without the final slash; rejects any host that is not this computer."""
    parsed = urllib.parse.urlparse(text)
    if parsed.scheme not in ("http", "https") or parsed.hostname not in LOCAL_HOSTS or parsed.username:
        raise argparse.ArgumentTypeError(
            f"'{text}' no es una API de esta computadora. Los eventos de prueba solo se envían a "
            + ", ".join(LOCAL_HOSTS) + ".")
    return text.rstrip("/")


def post_event(base_url: str, body: dict) -> dict:
    request = urllib.request.Request(base_url + "/api/events", data=json.dumps(body).encode("utf-8"),
                                     headers={"Content-Type": "application/json"}, method="POST")
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))  # never through a proxy
    with opener.open(request, timeout=60) as response:
        return json.load(response)


def send(base_url: str, run: str, post: Callable[[str, dict], dict] = post_event,
         pause: Callable[[float], None] = time.sleep) -> tuple[int, dict[str, float]]:
    """Sends the scenario. Returns the number of events and, per session with a result, the seconds from its
    first event to its first completed simulation, according to the times of the server."""
    sent = 0
    seconds: dict[str, float] = {}
    for session, source, steps in SCENARIO:
        first = None
        for step in steps:
            if not isinstance(step, str):
                pause(step)
                continue
            body = {"sessionId": f"{SESSION_PREFIX}{run}-{session}", "source": source, "name": step}
            if step == COMPLETED:
                body["properties"] = PROPERTIES
            received = dt.datetime.fromisoformat(post(base_url, body)["receivedAt"])
            sent += 1
            first = first or received
            if step == COMPLETED and session not in seconds:
                seconds[session] = (received - first).total_seconds()
    return sent, seconds


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Envía eventos de PRUEBA a una API local (no son datos de EXP2).")
    parser.add_argument("--url", type=local_url, required=True, help="API local, por ejemplo http://127.0.0.1:5050")
    args = parser.parse_args(argv)

    sent, seconds = send(args.url, uuid.uuid4().hex[:8])
    print(f"{sent} eventos de PRUEBA enviados a {args.url}.")
    for session, value in seconds.items():
        print(f"  {session}: {value:.1f} s hasta la primera simulación completada")
    print(f"Mediana esperada: {statistics.median(seconds.values()):.1f} s ({len(seconds)} sesiones medidas)")
    return 0


if __name__ == "__main__":
    sys.exit(main())

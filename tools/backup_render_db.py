"""Verify Render PostgreSQL and create a local custom-format backup (no dependencies)."""

import argparse
import getpass
import hashlib
import os
from datetime import datetime, timezone
from pathlib import Path
import shutil
import subprocess
import sys
import warnings
from urllib.parse import parse_qs, unquote, urlsplit


def connection_env(url):
    parsed = urlsplit(url.strip())
    if parsed.scheme not in {"postgres", "postgresql"} or not all(
        (parsed.hostname, parsed.username, parsed.password, parsed.path.strip("/"))
    ):
        raise ValueError("Use the complete external PostgreSQL URL from Render.")
    params = parse_qs(parsed.query)
    sslmode = params.get("sslmode", ["require"])[0]
    if sslmode not in {"require", "verify-ca", "verify-full"}:
        sslmode = "require"
    env = {key: value for key, value in os.environ.items() if not key.startswith("PG")}
    for key in ("PGSSLROOTCERT", "PGSSLCERT", "PGSSLKEY"):
        if key in os.environ:
            env[key] = os.environ[key]
    env.update(PGHOST=parsed.hostname, PGPORT=str(parsed.port or 5432),
               PGDATABASE=unquote(parsed.path.lstrip("/")), PGUSER=unquote(parsed.username),
               PGPASSWORD=unquote(parsed.password), PGSSLMODE=sslmode, PGCONNECT_TIMEOUT="15")
    return env


def run(command, env, capture=False):
    return subprocess.run(command, env=env, check=True, text=True,
                          stdout=subprocess.PIPE if capture else None)


def backup(output, env, verify_only=False):
    for tool in (("psql",) if verify_only else ("psql", "pg_dump", "pg_restore")):
        if not shutil.which(tool):
            raise RuntimeError(f"Missing {tool}. Install PostgreSQL 18 client tools and add them to PATH.")
    if not verify_only:
        run(["pg_dump", "--version"], env)
    print("Database connection and schema (no customer records):", flush=True)
    run(["psql", "-X", "-w", "-v", "ON_ERROR_STOP=1", "-c",
         "SELECT current_database() AS database, current_setting('server_version') AS version, "
         "current_setting('server_version_num') AS version_num;", "-c",
         "SELECT schemaname, tablename FROM pg_catalog.pg_tables "
         "WHERE schemaname NOT IN ('pg_catalog', 'information_schema') ORDER BY 1, 2;"], env)
    run(["psql", "-X", "-w", "-v", "ON_ERROR_STOP=1", "-c",
         "SELECT name AS expected_table, to_regclass('public.' || name) IS NOT NULL AS present "
         "FROM (VALUES ('admin_parameters'), ('parameter_changes'), ('usage_events'), "
         "('\"__EFMigrationsHistory\"')) AS expected(name);"], env)
    if verify_only:
        print("Schema inspection completed; review the present column. No backup created.")
        return
    output = output.expanduser().resolve()
    repo = Path(__file__).resolve().parents[1]
    if output == repo or repo in output.parents:
        raise ValueError("Choose a private backup directory outside the Git repository.")
    output.mkdir(parents=True, exist_ok=True, mode=0o700)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    final = output / f"hiposim-{stamp}.dump"
    partial = final.with_suffix(".partial")
    try:
        run(["pg_dump", "--no-password", "--format=custom", "--file", str(partial)], env)
        toc = run(["pg_restore", "--list", str(partial)], env, capture=True).stdout
        if partial.stat().st_size == 0 or "TABLE DATA" not in toc:
            raise RuntimeError("Archive is empty or contains no table-data entries.")
        # A full archive read detects additional corruption; it does not restore to a database.
        run(["pg_restore", "--file", os.devnull, str(partial)], env)
        with partial.open("rb") as file:
            digest = hashlib.file_digest(file, "sha256").hexdigest()
        partial.rename(final)
        final.with_suffix(".sha256").write_text(f"{digest}  {final.name}\n", encoding="utf-8")
        print(f"Backup: {final}\nBytes: {final.stat().st_size}\nSHA-256: {digest}")
        print("Archive verified. A restore into an isolated disposable database is still required.")
    finally:
        partial.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path.home() / "hiposim-private-backups")
    parser.add_argument("--verify-only", action="store_true", help="Inspect connection and schema without creating a backup.")
    args = parser.parse_args()
    if os.name == "posix":
        os.umask(0o077)
    try:
        with warnings.catch_warnings():
            warnings.simplefilter("error", getpass.GetPassWarning)
            url = getpass.getpass("Render External Database URL (hidden): ")
        backup(args.output, connection_env(url), args.verify_only)
    except (ValueError, RuntimeError, OSError, subprocess.CalledProcessError, getpass.GetPassWarning) as exc:
        print(f"Backup failed: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

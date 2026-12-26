"""One target for the offline SSH commands and fixture downloads."""
import os
import re


def host_alias():
    host = os.environ.get("SW_TEST_HOST") or "win10"
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*", host):
        raise ValueError("Invalid SSH alias")
    return host

from __future__ import annotations

from pathlib import Path
import sys

REPO_ROOT = Path(__file__).resolve().parents[2]
BACKEND_DIR = REPO_ROOT / "backend"
BACKEND_APP = BACKEND_DIR / "app"


def register_legacy_analytics() -> None:
    """Make backend/app/analytics importable without modifying it.

    The repository already has a top-level `app` package in backend/app. The
    Phase-2 package is named `app` in python-risk-engine. We append (never
    overwrite) the legacy app directory to this package's search path so
    `app.analytics.*` resolves to backend/app/analytics/* unchanged.
    """
    backend_dir = str(BACKEND_DIR)
    if backend_dir not in sys.path:
        sys.path.append(backend_dir)

    import app as current_app  # noqa: PLC0415 - intentional runtime path extension

    legacy_path = str(BACKEND_APP)
    if legacy_path not in list(current_app.__path__):
        current_app.__path__.append(legacy_path)

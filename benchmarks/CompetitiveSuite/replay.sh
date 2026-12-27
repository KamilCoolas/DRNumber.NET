#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
sha256sum -c frozen.sha256
python3 census.py --jobs "${JOBS:-4}"
python3 validate.py
python3 error_panel.py
python3 check_errors.py
python3 selftest.py
python3 dashboard.py
sha256sum -c results.sha256

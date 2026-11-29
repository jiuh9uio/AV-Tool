#!/bin/bash
# Baut die XLSM und fuehrt die VBA-Tests headless in LibreOffice aus (Kopie der Datei, Original bleibt unveraendert).
set -e
cd "$(dirname "$0")/.."
python3 build/build_xlsm.py
python3 tests/lint_vba.py
mkdir -p tests/out
cp dist/AVTool.xlsm tests/out/AVTool_test.xlsm
/usr/bin/python3 tests/lo_run.py tests/out/AVTool_test.xlsm modTests.RunAllTests tests/out/testlauf.txt tests/out/AVTool_nach_test.xlsm | head -400

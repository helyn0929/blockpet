#!/bin/bash
# 在 Firebase 模擬器上跑全部測試（Firestore＋Realtime Database）。不碰正式資料。
# 用法：tests/firebase/run.sh
set -euo pipefail
cd "$(dirname "$0")"
export PATH="/opt/homebrew/opt/openjdk@21/bin:$PATH"
if [ ! -d node_modules ]; then npm install --no-audit --no-fund; fi
if [ ! -d ../../tools/migrate/node_modules ]; then (cd ../../tools/migrate && npm install --no-audit --no-fund); fi
npx firebase emulators:exec \
  --config ../../firebase/firebase.json \
  --project demo-blockpet \
  --only firestore,database \
  "node --test --test-concurrency=1 test/*.test.mjs"

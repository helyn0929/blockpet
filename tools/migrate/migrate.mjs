#!/usr/bin/env node
// BlockPet 搬遷：Realtime Database → Firestore（只複製，不改、不刪舊節點）
// 說明：tools/migrate/README.md
//
// 模擬器：  FIRESTORE_EMULATOR_HOST=127.0.0.1:8080 FIREBASE_DATABASE_EMULATOR_HOST=127.0.0.1:9000 node migrate.mjs
// 正式資料：GOOGLE_APPLICATION_CREDENTIALS=/專案外/金鑰.json node migrate.mjs --prod
// 其他選項：--dry-run（只列出要寫什麼）、--cutover（搬完寫入切換時間，之後不能再搬）、--yes（不問，測試用）
import { createInterface } from 'node:readline/promises';
import { stdin, stdout } from 'node:process';
import { openAdmin } from './lib/admin.mjs';
import { runMigration, verifyCounts, markCutover, CutoverError } from './lib/run.mjs';

const args = new Set(process.argv.slice(2));
const prod = args.has('--prod');
const emulator = !!(process.env.FIRESTORE_EMULATOR_HOST && process.env.FIREBASE_DATABASE_EMULATOR_HOST);

if (!prod && !emulator) {
  console.error('沒有設定模擬器，也沒有加 --prod。為了安全，不連正式資料庫。');
  process.exit(2);
}
if (prod && emulator) {
  console.error('同時設定了模擬器和 --prod，請擇一。');
  process.exit(2);
}
if (prod && !process.env.GOOGLE_APPLICATION_CREDENTIALS) {
  console.error('正式資料需要服務帳戶金鑰：GOOGLE_APPLICATION_CREDENTIALS=/專案外的路徑/金鑰.json');
  process.exit(2);
}

const { fs, rtdb, target, close } = openAdmin({ prod });
console.log(`目標：${target}`);

async function ask(q) {
  if (args.has('--yes')) return true;
  const rl = createInterface({ input: stdin, output: stdout });
  const a = await rl.question(q);
  rl.close();
  return a.trim() === 'yes';
}

try {
  const plan = await runMigration({ fs, rtdb }, {
    dryRun: args.has('--dry-run'),
    log: (s) => console.log(s),
    confirm: () => ask(`\n要寫入 ${target} 嗎？輸入 yes 才開始：`),
  });
  if (plan.written) {
    const v = await verifyCounts({ fs }, plan);
    console.log('比對數量：', v.actual);
    if (!v.ok) { console.error('數量不一致：', v.diff); process.exitCode = 1; }
    else console.log('數量一致。');
    if (args.has('--cutover')) {
      if (await ask('\n寫入切換時間後，搬遷程式就不能再執行。輸入 yes 確認切換：')) {
        await markCutover({ fs });
        console.log('已寫入切換時間。');
      }
    }
    if (prod) console.log('\n提醒：搬完請到 Google Cloud 主控台 → IAM 與管理 → 服務帳戶，刪掉這次用的金鑰。');
  }
} catch (e) {
  if (e instanceof CutoverError) { console.error(e.message); process.exitCode = 3; }
  else { console.error(e); process.exitCode = 1; }
} finally {
  await close();
}

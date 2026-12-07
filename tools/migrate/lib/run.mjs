// 搬遷執行：讀 Realtime Database → planMigration → 寫 Firestore 和 roomMembers。
// 保護（使用者 2026-12-06 修正 4）：system/migration 有 cutoverAt（已切換）就拒絕執行。
// 只寫新位置，不改、不刪 Realtime Database 的舊節點（roomMembers 是新節點）。
import { planMigration } from './transform.mjs';

export const SOURCE_NODES = ['Users', 'Rooms', 'CampProfiles', 'CampCodes'];
export const MIGRATION_DOC = 'system/migration';

export class CutoverError extends Error {}

/** 讀搬遷來源（四個節點）。 */
export async function readSource(rtdb) {
  const src = {};
  for (const node of SOURCE_NODES) {
    const snap = await rtdb.ref(node).get();
    src[node] = snap.exists() ? snap.val() : {};
  }
  return src;
}

/** 已經切換了嗎（system/migration.cutoverAt 有值）。 */
export async function readMigrationState(fs) {
  const snap = await fs.doc(MIGRATION_DOC).get();
  return snap.exists ? snap.data() : null;
}

/**
 * 執行搬遷。
 * @param {{fs: import('firebase-admin/firestore').Firestore, rtdb: import('firebase-admin/database').Database}} db
 * @param {{dryRun?: boolean, confirm?: (plan) => Promise<boolean>, log?: (s: string) => void}} opts
 * @returns 計畫（數量、沒對應到的、警告）；dryRun 或沒確認時不寫。
 */
export async function runMigration({ fs, rtdb }, { dryRun = false, confirm, log = () => {} } = {}) {
  const state = await readMigrationState(fs);
  if (state?.cutoverAt) {
    throw new CutoverError(`已經在 ${state.cutoverAt.toDate?.().toISOString?.() ?? state.cutoverAt} 切換到 Firestore，搬遷程式不能再執行（會蓋掉切換後的新資料）。`);
  }

  const src = await readSource(rtdb);
  const plan = planMigration(src);
  log(`要寫 Firestore ${plan.docs.length} 份文件、Realtime Database roomMembers ${Object.keys(plan.roomMembers).length} 筆`);
  for (const [k, n] of Object.entries(plan.counts)) log(`  ${k}: ${n}`);
  if (plan.unmapped.length) log(`沒對應到、不搬的節點 ${plan.unmapped.length} 個：\n  ${plan.unmapped.join('\n  ')}`);
  if (plan.warnings.length) log(`警告 ${plan.warnings.length} 個：\n  ${plan.warnings.join('\n  ')}`);

  if (dryRun) return { ...plan, written: false };
  if (confirm && !(await confirm(plan))) { log('取消，沒有寫入任何資料。'); return { ...plan, written: false }; }

  // Firestore：同 ID 覆寫（切換前可以重跑，內容和 Realtime Database 一致）
  const writer = fs.bulkWriter();
  let failed = 0;
  writer.onWriteError((err) => {
    if (err.failedAttempts < 3) return true;
    failed++;
    log(`寫入失敗 ${err.documentRef.path}：${err.message}`);
    return false;
  });
  for (const { path, data } of plan.docs) writer.set(fs.doc(path), data);
  await writer.close();

  // Realtime Database：成員鏡像（新節點）
  if (Object.keys(plan.roomMembers).length) {
    const updates = {};
    for (const k of Object.keys(plan.roomMembers)) updates[`roomMembers/${k}`] = true;
    await rtdb.ref().update(updates);
  }

  await fs.doc(MIGRATION_DOC).set({
    lastRun: new Date(),
    lastCounts: plan.counts,
    lastFailed: failed,
  }, { merge: true });

  log(failed ? `完成，但有 ${failed} 份寫入失敗。` : '完成。');
  return { ...plan, written: true, failed };
}

/** 比對數量：Firestore 實際有幾份 vs 計畫（使用者、營地、成員、邀請碼、照片）。 */
export async function verifyCounts({ fs }, plan) {
  const count = async (q) => (await q.count().get()).data().count;
  const actual = {
    users: await count(fs.collection('users')),
    rooms: await count(fs.collection('rooms')),
    members: await count(fs.collectionGroup('members')),
    inviteCodes: await count(fs.collection('inviteCodes')),
    photos: await count(fs.collectionGroup('photos')),
  };
  const diff = {};
  for (const [k, n] of Object.entries(actual)) if (n !== plan.counts[k]) diff[k] = { expected: plan.counts[k], actual: n };
  return { actual, diff, ok: Object.keys(diff).length === 0 };
}

/** 切換：寫入 cutoverAt（之後搬遷程式拒絕執行）。 */
export async function markCutover({ fs }) {
  await fs.doc(MIGRATION_DOC).set({ cutoverAt: new Date() }, { merge: true });
}

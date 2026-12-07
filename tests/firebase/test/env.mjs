// 模擬器測試環境：載入 firebase/ 底下的 Firestore 規則和切換後的 Realtime Database 規則。
import { readFileSync } from 'node:fs';
import { initializeTestEnvironment } from '@firebase/rules-unit-testing';

export const PROJECT = 'demo-blockpet';
const read = (name) => readFileSync(new URL(`../../../firebase/${name}`, import.meta.url), 'utf8');

export async function makeEnv() {
  return initializeTestEnvironment({
    projectId: PROJECT,
    firestore: { rules: read('firestore.rules'), host: '127.0.0.1', port: 8080 },
    database: { rules: read('database.cutover.rules.json'), host: '127.0.0.1', port: 9000 },
  });
}

/** 用管理員權限（不檢查規則）準備資料。 */
export async function seedFirestore(env, docs) {
  const { doc, setDoc } = await import('firebase/firestore');
  await env.withSecurityRulesDisabled(async (ctx) => {
    const db = ctx.firestore();
    for (const [path, data] of Object.entries(docs)) await setDoc(doc(db, path), data);
  });
}

export async function seedRtdb(env, values) {
  const { ref, update } = await import('firebase/database');
  await env.withSecurityRulesDisabled(async (ctx) => {
    await update(ref(ctx.database()), values);
  });
}

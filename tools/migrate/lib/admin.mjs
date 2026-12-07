// 開 Firebase Admin（模擬器或正式資料）。
import { initializeApp, deleteApp, applicationDefault } from 'firebase-admin/app';
import { getFirestore } from 'firebase-admin/firestore';
import { getDatabase } from 'firebase-admin/database';

export const PROD_PROJECT = 'blockpet-fc23b';
export const PROD_DB_URL = 'https://blockpet-fc23b-default-rtdb.firebaseio.com';
export const EMU_PROJECT = 'demo-blockpet';

/** 模擬器的 Realtime Database 網址（namespace＝projectId-default-rtdb）。 */
export function emulatorDbUrl(projectId = EMU_PROJECT) {
  return `http://${process.env.FIREBASE_DATABASE_EMULATOR_HOST}?ns=${projectId}-default-rtdb`;
}

let seq = 0;

export function openAdmin({ prod = false, projectId = EMU_PROJECT } = {}) {
  const name = `migrate-${++seq}`;
  const app = prod
    ? initializeApp({ credential: applicationDefault(), projectId: PROD_PROJECT, databaseURL: PROD_DB_URL }, name)
    : initializeApp({ projectId, databaseURL: emulatorDbUrl(projectId) }, name);
  const fs = getFirestore(app);
  const rtdb = getDatabase(app);
  return {
    app, fs, rtdb,
    target: prod ? `正式資料（${PROD_PROJECT}）` : `模擬器（${projectId}）`,
    close: async () => { await rtdb.goOffline(); await deleteApp(app); },
  };
}

// Realtime Database 資料 → Firestore 文件（純函式，不連資料庫）。
// 對照表：docs/superpowers/specs/2026-12-06-firestore-mapping.md
// 輸入：Realtime Database 的 Users、Rooms、CampProfiles、CampCodes 四個節點（JSON）。
// 輸出：要寫的 Firestore 文件、要寫的 Realtime Database roomMembers、數量、沒對應到的節點、警告。

/** 時間欄位：數字（毫秒）、ISO 字串、手機當地時間字串都轉成 Date（Firestore 存成 Timestamp）。0＝沒有，不寫。 */
export const TIME_FIELDS = new Set([
  'at', 'bornAt', 'genStartAt', 'heartsAt', 'since', 'departAt', 'arriveAt', 'leaveAt',
  'homeAt', 'visibleAt', 'first', 'createdAt', 'lastActiveAt', 'timestamp',
]);
/** 值是「uid → 時間」的欄位。 */
export const TIME_MAP_FIELDS = new Set(['waitFrom']);

/** 舊照片的時間字串沒有時區，當成台灣時間（2026-12-06 使用者確認）。 */
export const LOCAL_TZ = '+08:00';

/** Rooms/{roomId} 底下留在 Realtime Database、不搬的節點。 */
export const STAYS_IN_RTDB = new Set(['Chat', 'postcardImg', 'editingBy', 'photoReplies', 'presence', 'chatRead']);

/** Rooms/{roomId} 底下的節點 → Firestore 子集合（一筆一份文件，ID 沿用）。 */
const SUBCOLLECTIONS = {
  decorations: 'decorations',
  guests: 'guests',
  passport: 'passport',
  friends: 'friends',
  matchIn: 'matchIn',
  matchOut: 'matchOut',
  blocked: 'blocked',
  blockedBy: 'blockedBy',
  postcards: 'postcards',
  sent: 'sent',
  departures: 'departures',
  eggBasket: 'eggBasket',
};

/** Rooms/{roomId} 底下的單一節點 → rooms/{roomId}/state/{doc}。 */
const STATE_DOCS = {
  trip: 'trip',
  tripLast: 'tripLast',
  postcardMeta: 'postcardMeta',
  departure: 'departure',
  roomState: 'room',
  shop: 'shop',
};

/** 另外處理的節點。 */
const HANDLED = new Set([
  'meta', 'members', 'petState', 'evolution', 'outfit', 'economy', 'dex', 'campScene',
  'polaroid', 'SharedPhotos',
  ...Object.keys(SUBCOLLECTIONS), ...Object.keys(STATE_DOCS),
]);

/** petState 裡不搬的舊欄位。 */
const PET_DROP = new Set(['currentHealth', 'lastUpdateTime', 'generation']);

const isObj = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);

/** 照片當地時間字串 "2026-11-30 00:09:59" → Date（+08:00）；ISO 字串照轉；轉不了回傳 null。 */
export function parseTimeString(s) {
  if (typeof s !== 'string' || s.trim() === '') return null;
  const t = s.trim();
  const local = /^(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2})(?::(\d{2}))?$/.exec(t);
  if (local) {
    const [, y, mo, d, h, mi, sec] = local;
    const ms = Date.parse(`${y}-${mo}-${d}T${h}:${mi}:${sec ?? '00'}${LOCAL_TZ}`);
    return Number.isNaN(ms) ? null : new Date(ms);
  }
  // ISO（有時區，例 2026-11-30T00:09:59.123Z 或 +08:00）
  if (/^\d{4}-\d{2}-\d{2}T.*(Z|[+-]\d{2}:?\d{2})$/.test(t)) {
    const ms = Date.parse(t);
    return Number.isNaN(ms) ? null : new Date(ms);
  }
  return null;
}

/**
 * 一個時間值 → Date；0、空的 → undefined（不寫）。
 * 轉不了的保留原值並記警告。
 */
export function toTime(v, where, warn) {
  if (v === null || v === undefined || v === '' || v === 0) return undefined;
  if (typeof v === 'number') {
    if (v < 0) { warn?.(`${where}：時間是負數 ${v}，保留原值`); return v; }
    // 毫秒（2001 年以後 > 1e12）；太小的當成秒數
    if (v < 1e11) { warn?.(`${where}：時間 ${v} 看起來是秒，乘 1000`); return new Date(v * 1000); }
    return new Date(v);
  }
  if (typeof v === 'string') {
    if (/^\d+$/.test(v)) return toTime(Number(v), where, warn);
    const d = parseTimeString(v);
    if (d) return d;
    warn?.(`${where}：看不懂的時間「${v}」，保留原值`);
    return v;
  }
  warn?.(`${where}：時間欄位不是數字或字串，保留原值`);
  return v;
}

/** 深層轉換時間欄位；undefined 的欄位拿掉。 */
export function convertTimes(value, where, warn) {
  if (Array.isArray(value)) return value.map((v, i) => convertTimes(v, `${where}[${i}]`, warn));
  if (!isObj(value)) return value;
  const out = {};
  for (const [k, v] of Object.entries(value)) {
    let nv;
    if (TIME_FIELDS.has(k) && !isObj(v)) nv = toTime(v, `${where}.${k}`, warn);
    else if (TIME_MAP_FIELDS.has(k) && isObj(v)) {
      nv = {};
      for (const [uid, t] of Object.entries(v)) {
        const c = toTime(t, `${where}.${k}.${uid}`, warn);
        if (c !== undefined) nv[uid] = c;
      }
    } else nv = convertTimes(v, `${where}.${k}`, warn);
    if (nv !== undefined) out[k] = nv;
  }
  return out;
}

/** 拍立得的照片鍵（和 C# PolaroidRules.PhotoKey 一樣）。 */
export function photoKey(fileName) {
  let s = '';
  for (const c of fileName ?? '') {
    if ('.#$[]/_'.includes(c)) s += '_' + c.charCodeAt(0).toString(16).padStart(2, '0');
    else s += c;
  }
  return s;
}

/** 一筆子集合資料 → 文件內容：物件照轉；單一值（例如封鎖的時間）包成 { at } 或 { value }。 */
function asDoc(v, where, warn) {
  if (isObj(v)) return convertTimes(v, where, warn);
  if (typeof v === 'number' && v > 1e11) return { at: new Date(v) };
  return { value: v };
}

/**
 * 主函式。
 * @param {{Users?:object, Rooms?:object, CampProfiles?:object, CampCodes?:object}} src
 * @returns {{docs: Array<{path:string, data:object}>, roomMembers: Record<string, true>,
 *            counts: Record<string, number>, unmapped: string[], warnings: string[]}}
 */
export function planMigration(src) {
  const docs = [];
  const roomMembers = {};
  const unmapped = [];
  const warnings = [];
  const warn = (m) => warnings.push(m);
  const counts = {
    users: 0, userCards: 0, rooms: 0, members: 0, inviteCodes: 0, campCodes: 0,
    campProfiles: 0, photos: 0, pets: 0, ledger: 0, dex: 0, polaroidOrphans: 0,
  };
  const add = (path, data, kind) => {
    docs.push({ path, data });
    if (kind) counts[kind] = (counts[kind] ?? 0) + 1;
  };

  // ─── 玩家 ───
  for (const [uid, u] of Object.entries(src.Users ?? {})) {
    if (!isObj(u)) { warn(`Users/${uid}：不是物件，跳過`); continue; }
    const user = {};
    if (u.account !== undefined) user.account = u.account;
    user.rooms = isObj(u.rooms) ? Object.keys(u.rooms).filter((r) => u.rooms[r]) : [];
    add(`users/${uid}`, user, 'users');
    const card = {};
    if (u.nickname !== undefined) card.nickname = u.nickname;
    if (u.avatarThumb !== undefined) card.avatarThumb = u.avatarThumb;
    add(`userCards/${uid}`, card, 'userCards');
    for (const k of Object.keys(u))
      if (!['account', 'rooms', 'nickname', 'avatarThumb', 'avatarBase64'].includes(k)) unmapped.push(`Users/${uid}/${k}`);
  }

  // ─── 營地代碼（地圖種子）───
  for (const [code, roomId] of Object.entries(src.CampCodes ?? {})) {
    if (typeof roomId !== 'string') { warn(`CampCodes/${code}：值不是營地 ID，跳過`); continue; }
    add(`campCodes/${code}`, { roomId }, 'campCodes');
  }

  // ─── 公開營地資料 ───
  for (const [roomId, p] of Object.entries(src.CampProfiles ?? {})) {
    if (!isObj(p)) { warn(`CampProfiles/${roomId}：不是物件，跳過`); continue; }
    const prof = {};
    for (const k of ['name', 'pet', 'breed', 'top', 'country']) if (p[k] !== undefined) prof[k] = p[k];
    if (p.members !== undefined) prof.memberCount = p.members;
    const at = toTime(p.at, `CampProfiles/${roomId}.at`, warn);
    if (at !== undefined) prof.at = at;
    add(`campProfiles/${roomId}`, prof, 'campProfiles');
    for (const k of Object.keys(p))
      if (!['roomId', 'name', 'pet', 'breed', 'top', 'country', 'members', 'at'].includes(k)) unmapped.push(`CampProfiles/${roomId}/${k}`);
  }

  // ─── 營地 ───
  for (const [roomId, room] of Object.entries(src.Rooms ?? {})) {
    if (!isObj(room)) { warn(`Rooms/${roomId}：不是物件，跳過`); continue; }
    const base = `rooms/${roomId}`;
    const meta = isObj(room.meta) ? room.meta : {};
    if (!isObj(room.meta)) warn(`Rooms/${roomId}：沒有 meta`);
    const memberIds = isObj(room.members) ? Object.keys(room.members).filter((u) => room.members[u]) : [];
    const pet = isObj(room.petState) ? room.petState : null;
    const gen = pet && Number.isInteger(pet.generation) ? pet.generation : 0;
    const petId = `gen${gen}`;

    // rooms/{roomId}
    const roomDoc = convertTimes(
      Object.fromEntries(['roomId', 'name', 'petName', 'ownerUserId', 'createdAt', 'lastActiveAt', 'campCode']
        .filter((k) => meta[k] !== undefined).map((k) => [k, meta[k]])),
      `Rooms/${roomId}/meta`, warn);
    roomDoc.roomId = roomId;
    roomDoc.memberCount = memberIds.length;
    roomDoc.currentPet = petId;
    add(base, roomDoc, 'rooms');
    for (const k of Object.keys(meta))
      if (!['roomId', 'name', 'petName', 'ownerUserId', 'createdAt', 'lastActiveAt', 'campCode'].includes(k)) unmapped.push(`Rooms/${roomId}/meta/${k}`);

    // 邀請碼＝營地 ID（現在的「加入營地」是輸入營地 ID）
    add(`inviteCodes/${roomId}`, { roomId }, 'inviteCodes');

    // 成員＋鏡像
    for (const uid of memberIds) {
      add(`${base}/members/${uid}`, { uid, role: uid === meta.ownerUserId ? 'owner' : 'member' }, 'members');
      roomMembers[`${roomId}/${uid}`] = true;
    }

    // 寵物（一代一份）＋進化、穿搭
    if (pet || room.evolution !== undefined || room.outfit !== undefined) {
      const p = {};
      for (const [k, v] of Object.entries(pet ?? {})) if (!PET_DROP.has(k)) p[k] = v;
      const petDoc = convertTimes(p, `Rooms/${roomId}/petState`, warn);
      if (room.evolution !== undefined) petDoc.evolution = convertTimes(room.evolution, `Rooms/${roomId}/evolution`, warn);
      if (room.outfit !== undefined) petDoc.outfit = room.outfit;
      add(`${base}/pets/${petId}`, petDoc, 'pets');
    }

    // 錢包、帳本
    if (isObj(room.economy)) {
      add(`${base}/wallet/main`, { coins: Number(room.economy.coins ?? 0) });
      for (const [id, e] of Object.entries(room.economy.ledger ?? {}))
        add(`${base}/ledger/${id}`, asDoc(e, `Rooms/${roomId}/economy/ledger/${id}`, warn), 'ledger');
      for (const k of Object.keys(room.economy))
        if (!['coins', 'ledger'].includes(k)) unmapped.push(`Rooms/${roomId}/economy/${k}`);
    } else if (room.economy !== undefined) warn(`Rooms/${roomId}/economy：不是物件，跳過`);

    // 圖鑑：系列/外型/紀錄 → 一筆一份
    for (const [series, forms] of Object.entries(isObj(room.dex) ? room.dex : {})) {
      if (!isObj(forms)) { warn(`Rooms/${roomId}/dex/${series}：不是物件，跳過`); continue; }
      for (const [type, recs] of Object.entries(forms)) {
        if (!isObj(recs)) { warn(`Rooms/${roomId}/dex/${series}/${type}：不是物件，跳過`); continue; }
        for (const [rec, v] of Object.entries(recs))
          add(`${base}/dex/${series}__${type}__${rec}`,
            { series, type, ...asDoc(v, `Rooms/${roomId}/dex/${series}/${type}/${rec}`, warn) }, 'dex');
      }
    }

    // 場景
    if (room.campScene !== undefined) add(`${base}/state/scene`, { campScene: room.campScene });

    // 單一節點 → state/*
    for (const [node, docId] of Object.entries(STATE_DOCS))
      if (room[node] !== undefined) add(`${base}/state/${docId}`, asDoc(room[node], `Rooms/${roomId}/${node}`, warn));

    // 子集合
    for (const [node, coll] of Object.entries(SUBCOLLECTIONS)) {
      const v = room[node];
      if (v === undefined) continue;
      if (!isObj(v)) { warn(`Rooms/${roomId}/${node}：不是物件，跳過`); continue; }
      for (const [id, item] of Object.entries(v))
        add(`${base}/${coll}/${id}`, asDoc(item, `Rooms/${roomId}/${node}/${id}`, warn), coll);
    }

    // 照片（不搬 imageBase64Jpg）＋預設 hit、replyCount＋拍立得
    const polaroid = isObj(room.polaroid) ? { ...room.polaroid } : {};
    for (const [id, ph] of Object.entries(isObj(room.SharedPhotos) ? room.SharedPhotos : {})) {
      if (!isObj(ph)) { warn(`Rooms/${roomId}/SharedPhotos/${id}：不是物件，跳過`); continue; }
      const { imageBase64Jpg, ...rest } = ph;
      const photo = convertTimes(rest, `Rooms/${roomId}/SharedPhotos/${id}`, warn);
      if (photo.hit === undefined) photo.hit = false;
      if (photo.replyCount === undefined) photo.replyCount = 0;
      const key = photoKey(ph.fileName);
      if (ph.fileName && polaroid[key] !== undefined) {
        photo.polaroid = convertTimes(polaroid[key], `Rooms/${roomId}/polaroid/${key}`, warn);
        delete polaroid[key];
      }
      add(`${base}/photos/${id}`, photo, 'photos');
    }
    for (const [key, v] of Object.entries(polaroid))
      add(`${base}/polaroidOrphans/${key}`, asDoc(v, `Rooms/${roomId}/polaroid/${key}`, warn), 'polaroidOrphans');

    // 沒對應到的節點（不搬，列出來）
    for (const k of Object.keys(room))
      if (!HANDLED.has(k) && !STAYS_IN_RTDB.has(k)) unmapped.push(`Rooms/${roomId}/${k}`);
  }

  return { docs, roomMembers, counts, unmapped, warnings };
}

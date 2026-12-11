using UnityEngine;

namespace BlockPet.Feed
{
    /// <summary>
    /// 寵物吃掉照片後開心翻一個跟斗（360°，2026-12-11 使用者決定；設計文件 5.25 ③）。
    /// 繞寵物圖的中心轉（不是繞腳底），轉的時候稍微往上抬。
    /// 寵物會走路、魚會擺動（AIController 每幀改位置和角度），所以和 PetHop 一樣：
    /// 每幀先拿掉上一幀加的角度和位移，其他腳本更新完再加回去，不會越轉越偏。
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class PetSpin : MonoBehaviour
    {
        public const float Duration = 0.7f;
        const float Lift = 0.3f; // 世界單位，轉到一半時抬最高

        Transform _target;
        Quaternion _appliedRot = Quaternion.identity;
        Vector3 _appliedPos;
        float _time = -1f;
        float _dir = 1f;

        /// <summary>正在翻跟斗（寵物反應泡泡等翻完再冒）。</summary>
        public static bool Playing { get; private set; }

        public static void Play(GameObject pet)
        {
            if (pet == null) return;
            var spin = pet.GetComponent<PetSpin>();
            if (spin == null) spin = pet.AddComponent<PetSpin>();
            spin._time = 0f;
            Playing = true;
        }

        void Update() => Undo();

        void LateUpdate()
        {
            if (_time < 0f) return;
            _time += Time.deltaTime;
            if (_time >= Duration) { _time = -1f; Playing = false; return; }

            var r = GetComponentInChildren<Renderer>();
            if (r == null || !r.enabled) return;
            _target = r.transform;
            // 往後翻：面向右邊時逆時針，面向左邊（左右翻過來）時順時針
            if (_time <= Time.deltaTime) _dir = _target.lossyScale.x < 0f ? -1f : 1f;

            float u = Mathf.Clamp01(_time / Duration);
            float e = 1f - Mathf.Pow(1f - u, 3f); // 先快後慢
            var q = Quaternion.Euler(0f, 0f, 360f * e * _dir);
            Vector3 center = r.bounds.center;
            Vector3 p = _target.position;
            Vector3 np = center + q * (p - center) + Vector3.up * (Lift * Mathf.Sin(u * Mathf.PI));
            _appliedPos = np - p;
            _appliedRot = q;
            _target.position = np;
            _target.rotation = q * _target.rotation;
        }

        void Undo()
        {
            if (_target == null) return;
            _target.rotation = Quaternion.Inverse(_appliedRot) * _target.rotation;
            _target.position -= _appliedPos;
            _target = null;
            _appliedRot = Quaternion.identity;
            _appliedPos = Vector3.zero;
        }

        void OnDisable()
        {
            Undo();
            _time = -1f;
            Playing = false;
        }
    }
}

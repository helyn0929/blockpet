using UnityEngine;

namespace BlockPet.Hand
{
    /// <summary>
    /// 新手導覽教學遮罩要知道的位置（docs/design/blockpet-onboarding-spec.md ⑨⑩，2026-12-10）：
    /// 寵物的點擊區、底部手牌那一塊、浮起的照片和「餵給」按鈕。只讀，不改手牌的行為。
    /// </summary>
    public partial class HandController
    {
        RectTransform _tutFeedButton, _tutHandArea;

        /// <summary>寵物的點擊區（每幀跟著寵物）。</summary>
        public RectTransform TutorialPetRect => _petHit;

        /// <summary>底部手牌那一塊（設計稿教學② 的亮區：中心 (195, 690)、230 × 120 的橢圓，放大成整排手牌）。</summary>
        public RectTransform TutorialHandArea
        {
            get
            {
                if (_tutHandArea == null && _design != null)
                {
                    _tutHandArea = Place(_design, "TutorialHandArea", 20, 600, 350, 172);
                    _tutHandArea.SetAsFirstSibling();
                }
                return _tutHandArea;
            }
        }

        /// <summary>浮起的照片（沒有浮起是 null）。</summary>
        public RectTransform TutorialRaisedRect => _selected != null && _popup != null && _popup.gameObject.activeInHierarchy ? _popup : null;

        /// <summary>浮起照片上的「餵給 ○○」按鈕。</summary>
        public RectTransform TutorialFeedButton => _tutFeedButton;

        // ── 範例照片（2026-12-10 使用者決定）：沒給相簿權限、相簿沒照片時，教學② 用範例照片當手牌 ──

        bool _demoHand;

        /// <summary>正在讀相簿（教學要等讀完才知道手牌有沒有照片）。</summary>
        public bool TutorialLoading => _loading;

        /// <summary>手牌換成範例照片（貼圖交給手牌管理）。</summary>
        public void TutorialUseDemoPhotos(System.Collections.Generic.IList<Texture2D> textures)
        {
            if (_selected != null) PutBack();
            foreach (var c in _photoCards)
            {
                if (c.texture != null) Destroy(c.texture);
                Destroy(c.rt.gameObject);
            }
            _photoCards.Clear();
            for (int i = 0; i < textures.Count; i++)
            {
                var p = new HandPhoto { id = BlockPet.Onboarding.OnboardingRules.DemoPhotoId(i), path = "", takenAtMs = 0 };
                _photoCards.Add(BuildPhotoCard(p, textures[i]));
            }
            _demoHand = true;
            LayoutCards(snap: !_dealt);
        }

        /// <summary>教學結束：範例照片收掉，換回真的相簿（沒照片就是空手牌）。</summary>
        public void TutorialClearDemoPhotos()
        {
            if (!_demoHand) return;
            _demoHand = false;
            Refresh();
        }

        /// <summary>重新讀相簿時：範例照片還在、相簿還是沒照片，就留著範例照片。</summary>
        bool KeepDemoHand(int albumCount)
        {
            if (!_demoHand) return false;
            if (albumCount > 0) { _demoHand = false; return false; } // 去設定打開權限回來了：換成真的照片
            UpdateEmptyState();
            return true;
        }
    }
}

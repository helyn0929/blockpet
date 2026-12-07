using BlockPet.Travel;
using UnityEngine;

namespace BlockPet.UI.Travel
{
    // 好友營地的樣子（設計文件 5.21 ⑥-4，2026-12-07）：
    // 新版營地卡（v>=2）用對方真的寵物和底圖、不上色；舊營地還沒更新資料，沿用自己的寵物和營地套顏色。
    public partial class TravelScreen
    {
        struct CampArt
        {
            public Texture scene;
            public Sprite pet;
            public Color sceneTint, petTint;
            public bool real;
        }

        /// <summary>地圖格子上的好友（找不到好友紀錄就用舊的上色）。</summary>
        CampArt ArtForSlot(int slot)
        {
            var f = _friendRecords.Find(r => r.slot == slot);
            return ArtForFriend(f != null ? f.roomId : null, slot);
        }

        /// <summary>好友營地：讀到新版營地卡就用真的，不然用舊的上色（tintIndex 決定顏色）。</summary>
        CampArt ArtForFriend(string roomId, int tintIndex)
        {
            var fb = FirebaseManager.Instance;
            var p = !_capture && fb != null && !string.IsNullOrEmpty(roomId) ? fb.FriendProfile(roomId) : null;
            return ArtFor(p, tintIndex);
        }

        CampArt ArtFor(CampProfile p, int tintIndex)
        {
            if (PostcardRules.HasRealLook(p))
            {
                var grid = BlockPet.Decoration.CampGrid.Load(p.scene);
                Texture scene = grid != null && grid.background != null ? grid.background.texture : null;
                Sprite pet = p.petIndex < 0 ? PetBreedArt.Egg() : PetBreedArt.ForLook(p.petIndex, string.IsNullOrEmpty(p.look) ? null : p.look);
                return new CampArt
                {
                    scene = scene != null ? scene : _skin != null ? _skin.campBackground : null,
                    pet = pet != null ? pet : _skin != null ? _skin.pet : null,
                    sceneTint = Color.white,
                    petTint = Color.white,
                    real = true,
                };
            }
            int i = Mathf.Abs(tintIndex);
            return new CampArt
            {
                scene = _skin != null ? _skin.campBackground : null,
                pet = _skin != null ? _skin.pet : null,
                sceneTint = FriendSceneTint[i % FriendSceneTint.Length],
                petTint = FriendPetTint[i % FriendPetTint.Length],
                real = false,
            };
        }
    }
}

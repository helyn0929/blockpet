using BlockPet.UI.Home;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlockPet.EditorTools.Pets
{
    /// <summary>
    /// 選單「BlockPet/Build Egg Hatch」（新空間開蛋，2026-11-15）：
    /// 品種圖匯入設定、建立 Resources/Pets/PetBreedArt；在營地寵物（AIController 那隻）加上 CampEggView 並接好蛋的圖。
    /// 命令列：Unity -batchmode -executeMethod BlockPet.EditorTools.Pets.EggSceneBuilder.BuildBatch
    /// </summary>
    public static class EggSceneBuilder
    {
        const string EggSpritePath = "Assets/Art/UI/Market/Sprites/egg_forest.png";
        const string ArtPath = "Assets/Resources/Pets/PetBreedArt.asset";
        /// <summary>照 PetBreeds.ArtIndex：牧羊犬三型、小丑魚一般／極致／彩虹。</summary>
        static readonly string[] BreedSprites =
        {
            "Assets/Art/Characters/Pets/character_dog_00.png",
            "Assets/Art/Characters/Pets/character_dog_01.png",
            "Assets/Art/Characters/Pets/character_fish_00.png",
            "Assets/Art/Characters/Pets/character_dog_02.png",
            "Assets/Art/Characters/Pets/character_fish_01.png",
            "Assets/Art/Characters/Pets/character_fish_02.png",
            "Assets/Art/Characters/Pets/character_cat_00.png", // 貓咪（2026-12-10，三型先用同一張）
        };

        /// <summary>品種圖的匯入設定照 dog00：Sprite、PPU 220、透明、不要 mipmap。</summary>
        static void ImportBreedSprites()
        {
            foreach (var path in BreedSprites)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                if (ti == null) { Debug.LogError("[Egg] 找不到 " + path); continue; }
                if (ti.textureType == TextureImporterType.Sprite && ti.spritePixelsPerUnit == 220f && !ti.mipmapEnabled) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spritePixelsPerUnit = 220f;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
        }

        static BlockPet.UI.PetBreedArt EnsureArt()
        {
            var art = AssetDatabase.LoadAssetAtPath<BlockPet.UI.PetBreedArt>(ArtPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<BlockPet.UI.PetBreedArt>();
                AssetDatabase.CreateAsset(art, ArtPath);
            }
            art.sprites = new Sprite[BreedSprites.Length];
            for (int i = 0; i < BreedSprites.Length; i++) art.sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(BreedSprites[i]);
            art.egg = AssetDatabase.LoadAssetAtPath<Sprite>(EggSpritePath);
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            return art;
        }

        [MenuItem("BlockPet/Build Egg Hatch")]
        public static void Build()
        {
            ImportBreedSprites();
            var art = EnsureArt();
            for (int i = 0; i < art.sprites.Length; i++) if (art.sprites[i] == null) Debug.LogError("[Egg] 品種圖沒載入：" + BreedSprites[i]);

            var ai = Object.FindObjectOfType<AIController>(true);
            if (ai == null) { Debug.LogError("[Egg] 場景裡找不到營地寵物（AIController）。請先打開 Feed 場景。"); return; }
            var pet = ai.gameObject;

            var egg = pet.GetComponent<CampEggView>();
            if (egg == null) egg = Undo.AddComponent<CampEggView>(pet);
            var so = new SerializedObject(egg);
            so.FindProperty("eggSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(EggSpritePath);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(pet.scene);
            Debug.Log($"[Egg] 完成：{pet.name} 加上 CampEggView。記得存檔場景。");
        }

        public static void BuildBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Feed.unity");
            Build();
            EditorSceneManager.SaveOpenScenes();
        }
    }
}

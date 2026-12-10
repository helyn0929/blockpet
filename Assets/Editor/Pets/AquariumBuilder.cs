using System.Collections.Generic;
using BlockPet.Decoration;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlockPet.EditorTools.Pets
{
    /// <summary>
    /// 選單「BlockPet/Build Aquarium」（水族館，2026-11-15；素材 docs/aquarium/blockpet_aquarium_pack.zip）：
    /// 1. bg_aquarium.png、小魚影格的匯入設定
    /// 2. Resources/Camp/CampGrid_aquarium（給魚：petKind fish、免費；格子只在沙地上）
    /// 3. 營地背景物件加上 AquariumFishSchool（背景小魚群）
    /// 4. SwimBounds（小丑魚游的範圍）接到營地寵物的 AIController
    /// 命令列：Unity -batchmode -executeMethod BlockPet.EditorTools.Pets.AquariumBuilder.BuildBatch
    /// </summary>
    public static class AquariumBuilder
    {
        const string BackgroundPath = "Assets/Art/Background/bg_aquarium.png";
        const string FishFolder = "Assets/Art/Background/AquariumFish/";
        const string GridPath = "Assets/Resources/Camp/CampGrid_aquarium.asset";
        const string ForestGridPath = "Assets/Resources/Camp/CampGrid_meadow.asset"; // 對齊用：森林 2026-12-10 拿掉，大草地的對齊值和森林一樣
        static readonly string[] FishColors = { "blue", "orange", "pink", "purple", "red", "yellow" };

        /// <summary>
        /// 沙地上的格子：bg_aquarium.png（1080 × 1920，高度撐滿畫面 10 世界單位）沙地的上緣約 (0,1430)→(1080,1320)、
        /// 下緣約 (0,1610)→(1080,1545)；整個菱形都在沙地裡、左右留在手機畫面看得到的範圍（x 110～970 px）的格子。
        /// </summary>
        static readonly Cell[] SandCells =
        {
            new Cell(5, 8),
            new Cell(5, 9),
            new Cell(6, 6),
            new Cell(6, 7),
            new Cell(6, 8),
            new Cell(6, 9),
            new Cell(7, 5),
            new Cell(7, 6),
            new Cell(7, 7),
            new Cell(7, 8),
            new Cell(8, 4),
            new Cell(8, 5),
            new Cell(8, 6),
            new Cell(8, 7),
            new Cell(9, 5),
        };

        [MenuItem("BlockPet/Build Aquarium")]
        public static void Build()
        {
            Import(BackgroundPath, 250f);
            var fish = new List<Sprite>();
            foreach (var c in FishColors)
                for (int n = 1; n <= 2; n++)
                {
                    string path = FishFolder + "fish_" + c + "_" + n + ".png";
                    Import(path, 100f);
                    var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (s == null) Debug.LogError("[Aquarium] 找不到 " + path);
                    fish.Add(s);
                }

            var forest = AssetDatabase.LoadAssetAtPath<CampGrid>(ForestGridPath);
            var grid = AssetDatabase.LoadAssetAtPath<CampGrid>(GridPath);
            if (grid == null)
            {
                grid = ScriptableObject.CreateInstance<CampGrid>();
                AssetDatabase.CreateAsset(grid, GridPath);
            }
            grid.sceneId = AquariumFishSchool.SceneId;
            grid.displayName = "水族館";
            grid.petKind = "fish";
            grid.unlockItemId = "";
            grid.background = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);
            if (forest != null) { grid.worldOrigin = forest.worldOrigin; grid.tileWorldWidth = forest.tileWorldWidth; }
            grid.cells = new List<Cell>(SandCells);
            grid.blocked = new List<Cell>();
            grid.extensions = new List<GridExtension>();
            EditorUtility.SetDirty(grid);
            AssetDatabase.SaveAssets();

            var bg = Object.FindObjectOfType<CampBackground>(true);
            if (bg == null) { Debug.LogError("[Aquarium] 場景裡找不到 CampBackground。請先打開 Feed 場景。"); return; }
            var school = bg.GetComponent<AquariumFishSchool>();
            if (school == null) school = Undo.AddComponent<AquariumFishSchool>(bg.gameObject);
            var so = new SerializedObject(school);
            var frames = so.FindProperty("frames");
            frames.arraySize = fish.Count;
            for (int i = 0; i < fish.Count; i++) frames.GetArrayElementAtIndex(i).objectReferenceValue = fish[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            BuildSwimBounds();
            EditorSceneManager.MarkSceneDirty(bg.gameObject.scene);
            Debug.Log($"[Aquarium] 完成：CampGrid_aquarium {grid.cells.Count} 格、小魚 {fish.Count} 張。記得存檔場景。");
        }

        /// <summary>
        /// 魚游的範圍（SwimBounds，PolygonCollider2D）：bg_aquarium.png 水面（約 y 560 px）以下、沙地上緣（約 y 1380 px）以上，
        /// 換成世界座標（高度撐滿 10 單位：y = (960 − px) / 192）約 y −2.1～2.0；左右留在手機畫面裡 x −2.0～2.0。
        /// </summary>
        static void BuildSwimBounds()
        {
            var ai = Object.FindObjectOfType<AIController>(true);
            if (ai == null) { Debug.LogError("[Aquarium] 找不到營地寵物（AIController）"); return; }
            var go = GameObject.Find("SwimBounds");
            if (go == null) go = new GameObject("SwimBounds");
            go.transform.position = Vector3.zero;
            var poly = go.GetComponent<PolygonCollider2D>();
            if (poly == null) poly = go.AddComponent<PolygonCollider2D>();
            poly.isTrigger = true;
            poly.points = new[] { new Vector2(-2.0f, 2.0f), new Vector2(2.0f, 2.0f), new Vector2(2.0f, -2.1f), new Vector2(-2.0f, -2.1f) };
            var so = new SerializedObject(ai);
            so.FindProperty("swimBounds").objectReferenceValue = poly;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Import(string path, float ppu)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) { Debug.LogError("[Aquarium] 找不到 " + path); return; }
            if (ti.textureType == TextureImporterType.Sprite && ti.spritePixelsPerUnit == ppu && !ti.mipmapEnabled && ti.spriteImportMode == SpriteImportMode.Single) return;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ppu;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }

        public static void BuildBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Feed.unity");
            Build();
            EditorSceneManager.SaveOpenScenes();
        }
    }
}

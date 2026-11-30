using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 前期难度分层 —— 变体关卡包（高手版 ChessPackInfo_A_GS / 大师版 ChessPackInfo_A_DS）一键构建。
///
/// 手工烘培有三个必踩的坑，本工具一次规避：
/// 1) 忘建 SO 或忘设 assetBundleName：运行时 AdvancedBundleLoader 加载不到，
///    路由静默退化为"全员标准版"，日志只有一条 Warning，很容易误判为"功能没生效"；
/// 2) emoji 关卡丢图：变体 json 已内嵌 `{n}_1_emoji`，正常情况下不依赖 csv；
///    这里仍传一份裁剪表兜底，并在校验里比对"emoji 关数是否少于标准包"；
/// 3) 烘完不核对：漏关 / 越界到 101+ / 空 pass / emoji 变少都看不出来，要等进关才崩。
///
/// 菜单：Tools/变体关卡包一键构建（GS/DS）
/// </summary>
public static class VariantPackBuilder
{
    private const string LOCALIZATION_DIR = "Assets/FourWordIdiom/MultipleData/StageDatas/Localization";
    private const string SO_DIR = "Assets/FourWordIdiom/MultipleData/StageDatas/Localization/ChineseSimplified";
    private const string BUNDLE_NAME = "chinesesimplified";

    private const string GS_JSON = LOCALIZATION_DIR + "/DL_20261119gs.json";
    private const string DS_JSON = LOCALIZATION_DIR + "/DL_20261119ds.json";
    private const string EMOJI_CSV = LOCALIZATION_DIR + "/Emoji关卡配置_2-100.csv";
    private const string STANDARD_SO = SO_DIR + "/ChessPackInfo_A.asset";

    /// <summary>变体包应覆盖的关卡区间（与 AbilityPackRouter 常量保持一致）</summary>
    private const int VARIANT_START = 2;
    private const int VARIANT_END = 100;
    private const int VARIANT_EXPECT_COUNT = VARIANT_END - VARIANT_START + 1;

    [MenuItem("Tools/变体关卡包一键构建（GS/DS）")]
    public static void BuildAll()
    {
        var report = new StringBuilder();
        report.AppendLine($"变体区间：{VARIANT_START}~{VARIANT_END}，期望 {VARIANT_EXPECT_COUNT} 关");
        report.AppendLine();

        // 用 & 而非 &&：两个包都要产出，不能因为一个失败就跳过另一个
        bool okGs = BuildOne("ChessPackInfo_A_GS", GS_JSON, report);
        bool okDs = BuildOne("ChessPackInfo_A_DS", DS_JSON, report);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        report.AppendLine();
        report.AppendLine(okGs && okDs ? "✓ 全部通过" : "✗ 存在未通过项，见上方 ⚠ / ✗");
        Debug.Log("[变体包]" + report);
        EditorUtility.DisplayDialog("变体关卡包构建", report.ToString(), "确定");
    }

    private static bool BuildOne(string soName, string jsonPath, StringBuilder report)
    {
        string soPath = SO_DIR + "/" + soName + ".asset";

        var json = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
        if (json == null)
        {
            report.AppendLine($"✗ {soName}");
            report.AppendLine($"   找不到 JSON：{jsonPath}");
            return false;
        }

        var csv = AssetDatabase.LoadAssetAtPath<TextAsset>(EMOJI_CSV);
        if (csv == null)
            report.AppendLine($"   ⚠ 未找到 {EMOJI_CSV}，仅依赖 json 内嵌的 emoji（正常情况下够用）");

        bool isNew = false;
        var so = AssetDatabase.LoadAssetAtPath<ChessPackInfo>(soPath);
        if (so == null)
        {
            so = ScriptableObject.CreateInstance<ChessPackInfo>();
            AssetDatabase.CreateAsset(so, soPath);
            isNew = true;
        }

        so.BuildFromJson(json.text, csv != null ? csv.text : string.Empty);
        EditorUtility.SetDirty(so);
        AssetDatabase.SaveAssets();

        // ★ assetBundleName 必须与标准包一致；不一致时运行时加载不到，功能等于没开
        var importer = AssetImporter.GetAtPath(soPath);
        if (importer != null && importer.assetBundleName != BUNDLE_NAME)
        {
            importer.assetBundleName = BUNDLE_NAME;
            importer.SaveAndReimport();
        }

        // SaveAndReimport 会重载资产，重新取一次再校验
        var built = AssetDatabase.LoadAssetAtPath<ChessPackInfo>(soPath);
        var std = AssetDatabase.LoadAssetAtPath<ChessPackInfo>(STANDARD_SO);
        return Validate(soName, soPath, built, std, isNew, report);
    }

    private static bool Validate(string soName, string soPath, ChessPackInfo built, ChessPackInfo std,
                                 bool isNew, StringBuilder report)
    {
        if (built == null || built.PackInfos == null)
        {
            report.AppendLine($"✗ {soName}：SO 加载失败 {soPath}");
            return false;
        }

        int count = built.PackInfos.Count;
        int emptyPass = 0, emojiCount = 0, minLv = int.MaxValue, maxLv = 0;
        foreach (var c in built.PackInfos)
        {
            if (c == null) { emptyPass++; continue; }
            if (string.IsNullOrEmpty(c.pass)) emptyPass++;
            if (!string.IsNullOrEmpty(c.emoji)) emojiCount++;
            var seg = (c.levelDiff ?? string.Empty).Split('_');
            if (seg.Length > 0 && int.TryParse(seg[0], out int lv))
            {
                if (lv < minLv) minLv = lv;
                if (lv > maxLv) maxLv = lv;
            }
        }

        // 与标准包逐关比对，得出"真正有差异的关卡数"
        // 同时统计标准包里 2-100 的 emoji 关数，作为变体包的期望值 ——
        // emoji 丢了不会崩，只会静默少几个图示提示，必须在这里卡住。
        int diffCount = 0, missing = 0, expectEmoji = 0;
        if (std != null)
        {
            for (int n = VARIANT_START; n <= VARIANT_END; n++)
            {
                var a = std.Get(n);
                var b = built.Get(n);
                if (b == null || string.IsNullOrEmpty(b.pass)) { missing++; continue; }
                if (a == null) continue;
                if (!string.IsNullOrEmpty(a.emoji)) expectEmoji++;
                if (a.pass != b.pass || a.russ != b.russ) diffCount++;
            }
        }
        bool emojiOk = std == null || emojiCount >= expectEmoji;

        var imp = AssetImporter.GetAtPath(soPath);
        string bundle = imp != null ? imp.assetBundleName : "<无 importer>";
        bool bundleOk = bundle == BUNDLE_NAME;

        bool pass = count == VARIANT_EXPECT_COUNT
                    && emptyPass == 0
                    && minLv == VARIANT_START
                    && maxLv == VARIANT_END
                    && bundleOk
                    && emojiOk
                    && (std == null || missing == 0);

        report.AppendLine($"{(pass ? "✓" : "✗")} {soName}{(isNew ? "（新建）" : "（覆盖）")}");
        report.AppendLine($"   关卡 {count} 关（{minLv}~{maxLv}），期望 {VARIANT_EXPECT_COUNT} 关（{VARIANT_START}~{VARIANT_END}）");
        report.AppendLine($"   emoji {emojiCount} 关（标准包同期 {expectEmoji} 关），空 pass {emptyPass} 关，缺失变体关 {missing} 关");
        report.AppendLine(std != null
            ? $"   与标准包内容不同：{diffCount}/{VARIANT_EXPECT_COUNT} 关"
            : "   ⚠ 未找到标准包 ChessPackInfo_A，跳过差异比对");
        report.AppendLine($"   assetBundleName = {bundle}{(bundleOk ? "" : "（应为 " + BUNDLE_NAME + "）")}");
        report.AppendLine();
        return pass;
    }
}

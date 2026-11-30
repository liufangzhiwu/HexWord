using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;


public class CrayLevelBuilder : EditorWindow
{
    [MenuItem("Tools/成语关卡烘培器")]
    static void OpenWin() => GetWindow<CrayLevelBuilder>("成语关卡烘培器");

    /* 默认路径 ************ 按自己实际路径改 ************ */
    private const string JSON_PATH = "Assets/MindWordPlay/AssetFiles/Localization/ChineseSimplified/cypzData.json";
    private const string SO_PATH = "Assets/MindWordPlay/AssetFiles/Objects/ChessPackInfo.asset";

    // ★ emoji 关卡配置：标准包 json（DL_2026*.json）里没有 emoji 字段，烘焙时必须补一份，
    //   否则新建 SO 的 emoji 关卡会全部丢图。
    //   默认用**完整版**：裁剪版（_2-100）只覆盖变体包区间，拿去烘标准包会丢掉 100 关以后的 emoji。
    //   变体包的 json 已内嵌 emoji 字段，传完整版也不会出错 ——
    //   BuildFromJson 只为 json 里已存在的关卡补 emoji，多余关卡仅计数并打一条 Warning。
    private const string EMOJI_CSV_PATH =
        "Assets/FourWordIdiom/MultipleData/StageDatas/Localization/Emoji关卡配置.csv";

    private TextAsset jsonFile;
    private TextAsset emojiCsv;
    private ChessPackInfo targetSO;

    private void OnEnable()
    {
        jsonFile = AssetDatabase.LoadAssetAtPath<TextAsset>(JSON_PATH);
        targetSO = AssetDatabase.LoadAssetAtPath<ChessPackInfo>(SO_PATH);
        emojiCsv = AssetDatabase.LoadAssetAtPath<TextAsset>(EMOJI_CSV_PATH);
    }
    private void OnGUI()
    {
        GUILayout.Label("1. 把 JSON 拖进来（可选，覆盖默认路径）");
        jsonFile = (TextAsset) EditorGUILayout.ObjectField("JSON 文件", jsonFile, typeof(TextAsset), false);

        GUILayout.Label("2. 把/或创建 SO 拖进来");
        targetSO = (ChessPackInfo) EditorGUILayout.ObjectField("配置 SO", targetSO, typeof(ChessPackInfo), false);

        emojiCsv = (TextAsset) EditorGUILayout.ObjectField("Emoji 配置表", emojiCsv, typeof(TextAsset), false);

        GUILayout.Space(5);
        if (GUILayout.Button("③ 一键烘焙"))
        {
            if (!jsonFile)
            {
                EditorUtility.DisplayDialog("错误", "请先拖入 JSON 文件! ", "确定");
                return;
            }

            if (!targetSO)
            {
                targetSO = CreateInstance<ChessPackInfo>();
                AssetDatabase.CreateAsset(targetSO, SO_PATH);
                AssetDatabase.SaveAssets();
            }

            targetSO.BuildFromJson(jsonFile.text, emojiCsv != null ? emojiCsv.text : string.Empty);
            AssetDatabase.SaveAssets();

            int count = targetSO.PackInfos?.Count ?? 0;
            int emojiCount = 0;
            int firstLv = int.MaxValue, lastLv = 0, emptyPass = 0;
            if (targetSO.PackInfos != null)
            {
                foreach (var c in targetSO.PackInfos)
                {
                    if (c == null) continue;
                    if (!string.IsNullOrEmpty(c.emoji)) emojiCount++;
                    if (string.IsNullOrEmpty(c.pass)) emptyPass++;
                    var seg = (c.levelDiff ?? string.Empty).Split('_');
                    if (seg.Length > 0 && int.TryParse(seg[0], out int lv))
                    {
                        if (lv < firstLv) firstLv = lv;
                        if (lv > lastLv) lastLv = lv;
                    }
                }
            }

            Debug.Log($"[烘培] {targetSO.name} 完成：{count} 关（{firstLv}~{lastLv}），" +
                      $"带 emoji {emojiCount} 关，空 pass {emptyPass} 关，源 {jsonFile.name}");

            string hint = string.Empty;
            // 变体包应为 2-100 共 99 关；数量不对说明 json 漏关或越界
            if (count != 7200 && count != 0 && count != 99)
                hint = $"\n\n⚠ 关卡数 {count} 既不是标准包（7200）也不是变体包（99），请核对 json。";
            if (emptyPass > 0)
                hint += $"\n\n⚠ 有 {emptyPass} 关 pass 为空（会空引用），请检查源 json。";

            EditorUtility.DisplayDialog("完成",
                $"成语关卡已烘培进 SO！\n共 {count} 关（{firstLv}~{lastLv}）\n带 emoji：{emojiCount} 关\n源文件：{jsonFile.name}{hint}", "确定");
        }

        GUILayout.Space(10);
        if(GUILayout.Button("打开 SO 资产"))
            Selection.activeObject = targetSO;
    }

}

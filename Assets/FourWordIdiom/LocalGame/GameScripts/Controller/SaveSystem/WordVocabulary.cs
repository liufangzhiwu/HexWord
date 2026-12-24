using System.Collections;
using System.Collections.Generic;
//using Beebyte.Obfuscator;
using UnityEngine;

public class WordVocabulary<T>
{
    /// <summary>
    /// 关卡内词语（生词本）
    /// </summary>
    //[SkipRename]
    public List<T> LevelWords { get; set; } = new List<T>();

    /// <summary>
    /// 用户词库
    /// </summary>
    //[SkipRename]
    public List<T> UserNotes { get; set; } = new List<T>();

    /// <summary>
    /// 新收藏且角标尚未消失的词语（点击该词条 或 收藏满 48 小时后移除）
    /// </summary>
    //[SkipRename]
    public List<T> NewUserNotes { get; set; } = new List<T>();

    /// <summary>
    /// 新收藏词语的收藏时间（词 → "yyyy-MM-dd HH:mm:ss"），用于判定 48 小时角标过期。
    /// 与 NewUserNotes 并行，老存档无此字段时按当前时间补记。
    /// </summary>
    //[SkipRename]
    public Dictionary<string, string> NewUserNoteTimes { get; set; } = new Dictionary<string, string>();
}




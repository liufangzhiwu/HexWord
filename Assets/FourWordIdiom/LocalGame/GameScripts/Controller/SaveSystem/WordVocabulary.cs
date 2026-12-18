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
    /// 新收藏且收藏后尚未进入过生词本界面的词语（进入生词本界面后清空）
    /// </summary>
    //[SkipRename]
    public List<T> NewUserNotes { get; set; } = new List<T>();
}




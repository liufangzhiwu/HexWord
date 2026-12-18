using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Middleware;
using UnityEngine;

public class DictionaryEntry
{
    public string Word { get; set; }
    public string Definition { get; set; }//意味
    public string Pinyin { get; set; }
    public string Example { get; set; }//用例
    public string Synonym { get; set; }//近义词

    public DictionaryEntry(string word, string definition, string pinyin, string example, string synonym)
    {
        Word = word;
        Definition = definition;
        Pinyin = pinyin;
        Example = example;
        Synonym = synonym;
    }
}

public class WordVocabularyManager
{
    private static WordVocabularyManager _instance;
    private Dictionary<string, DictionaryEntry> entries;
    private Dictionary<char, string> charToPinyinMap;
    
    public WordVocabularyManager()
    {
        entries = new Dictionary<string, DictionaryEntry>();
        charToPinyinMap = new Dictionary<char, string>(); // 🌟 初始化
    }

    // 单例访问点
    public static WordVocabularyManager Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new WordVocabularyManager();
            }
            return _instance;
        }
    }

    /// <summary>
    /// 加载词库
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public async Task LoadEntriesAsync()
    {
        // 加载 TextAsset
        TextAsset textAsset = AdvancedBundleLoader.SharedInstance.LoadTextFile(ToolUtil.GetLanguageBundle(),"config_wordBan");
        if (textAsset == null)
        {
            Debug.LogError("Could not load the dictionary file.");
            return;
        }

        // 使用 StringReader 读取内容
        using (StringReader reader = new StringReader(textAsset.text))
        {
            string line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                // 按 '#' 拆分字符串
                var parts = line.Split(new[] { '#' }, StringSplitOptions.RemoveEmptyEntries)
                //.Select(part => part.Replace(" ", "")) // 移除所有空格字符并修剪前后空格
                .ToArray(); // 转换为数组

                if (parts.Length >2)
                {
                    var word = parts[0].Trim();
                    var pinyin = parts[1];
                    var definition = parts.Length > 2 ? parts[2].Trim() : null;
                    //var synonyms = new List<string>(parts[3].Trim().Split(';'));
                    var example="";
                    // if (parts.Length > 3)
                    // {
                    //     example = parts[3].Trim().Length>2?parts[3]:""; 
                    // }
                    var synonym ="";
                    if (parts.Length > 3)
                    {
                        synonym = parts[3].Trim().Length>2?parts[3]:""; 
                    }

                    var entry = new DictionaryEntry(word, definition, pinyin, example, synonym);
                    entries[word] = entry; // 存入字典
                    
                    // ==========================================
                    // 🌟 核心逻辑：拆分成语，提取单字拼音
                    // ==========================================
                    string[] syllables = pinyin.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    // 遍历成语的每个字，和拼音一一对应
                    for (int i = 0; i < Math.Min(word.Length, syllables.Length); i++)
                    {
                        char c = word[i];
                        // 存入单字字典，如果遇到多音字，保留第一个读音即可
                        if (!charToPinyinMap.ContainsKey(c))
                        {
                            charToPinyinMap[c] = syllables[i];
                        }
                    }
                }
            }
        }
    }

    public DictionaryEntry GetEntry(string word)
    {
        entries.TryGetValue(word, out var entry);
        return entry;
    }

    /// <summary>
    /// 按字数从少到多排列（字数相同保持原有顺序），关内列表与详情翻页共用，保证 PageIndex 一致
    /// </summary>
    public static List<string> SortByWordLength(IEnumerable<string> words)
    {
        if (words == null) return new List<string>();
        return words.OrderBy(word => string.IsNullOrEmpty(word) ? 0 : word.Length).ToList();
    }

    /// <summary>
    /// 取词语拼音首字母（A-Z）；词条缺失或无拼音时返回 '#'
    /// </summary>
    public char GetPinyinFirstLetter(string word)
    {
        DictionaryEntry entry = GetEntry(word);
        if (entry == null || string.IsNullOrEmpty(entry.Pinyin)) return '#';
        string pinyin = entry.Pinyin.Trim();
        if (pinyin.Length == 0) return '#';
        char c = char.ToLowerInvariant(pinyin[0]);
        if (c >= 'a' && c <= 'z') return char.ToUpperInvariant(c);
        return '#';
    }

    /// <summary>
    /// 生词本按拼音首字母 A-Z 排序（无拼音的归入 '#' 排最后）；同字母内按完整拼音升序。
    /// 生词本列表与词条详情翻页共用，保证 PageIndex 一致。
    /// </summary>
    public List<string> SortNoteBookByLetter(IEnumerable<string> words)
    {
        if (words == null) return new List<string>();
        return words
            .OrderBy(GetLetterOrder)
            .ThenBy(GetPinyinSortKey, StringComparer.Ordinal)
            .ThenBy(word => word, StringComparer.Ordinal)
            .ToList();
    }

    private int GetLetterOrder(string word)
    {
        char c = GetPinyinFirstLetter(word);
        return c == '#' ? 26 : c - 'A';
    }

    /// <summary>排序键：去掉声调后的拼音，无拼音时退回原文</summary>
    private string GetPinyinSortKey(string word)
    {
        DictionaryEntry entry = GetEntry(word);
        if (entry == null || string.IsNullOrEmpty(entry.Pinyin))
            return word ?? "";
        return StripPinyinTones(entry.Pinyin.Trim());
    }

    private static string StripPinyinTones(string pinyin)
    {
        var sb = new System.Text.StringBuilder(pinyin.Length);
        foreach (char raw in pinyin)
        {
            char c = char.ToLowerInvariant(raw);
            switch (c)
            {
                case 'ā': case 'á': case 'ǎ': case 'à': sb.Append('a'); break;
                case 'ē': case 'é': case 'ě': case 'è': sb.Append('e'); break;
                case 'ī': case 'í': case 'ǐ': case 'ì': sb.Append('i'); break;
                case 'ō': case 'ó': case 'ǒ': case 'ò': sb.Append('o'); break;
                case 'ū': case 'ú': case 'ǔ': case 'ù': sb.Append('u'); break;
                case 'ǖ': case 'ǘ': case 'ǚ': case 'ǜ': case 'ü': sb.Append('v'); break;
                case 'ń': case 'ň': case 'ǹ': sb.Append('n'); break;
                case 'ḿ': sb.Append('m'); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    // 🌟 3. 新增：供外部调用的单字拼音查询接口
    public string GetCharPinyin(string character)
    {
        if (string.IsNullOrEmpty(character)) return "";
        
        // 查字典，查到返回拼音（如 "gāng"），查不到返回原汉字兜底
        if (charToPinyinMap.TryGetValue(character[0], out string pinyin))
        {
            return pinyin;
        }
        return character; 
    }
}



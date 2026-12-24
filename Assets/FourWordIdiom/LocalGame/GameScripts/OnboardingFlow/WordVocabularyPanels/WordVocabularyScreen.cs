using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class WordVocabularyScreen : UIWindow
{        
    [SerializeField] private Button closeBtn; // 关闭按钮
    [SerializeField] private Text headTitle; // 关闭按钮
    [SerializeField] private WordButton wordProfab; // 词语预设
   
    [SerializeField] private Transform wordsVocabularyParent; // 词语父对象
    [SerializeField] private int letterHeaderFontSize = 100;   // 字母分组标题字号
    [SerializeField] private float letterHeaderHeight = 110f;  // 字母分组标题高度
    [SerializeField] private Color letterHeaderColor = new Color(0.196f, 0.224f, 0.4f, 1f); // 字母分组标题颜色（与词条文字一致）

    private ObjectPool objectPool; // 对象池实例
    private Dictionary<string, WordButton> NoteBooks = new Dictionary<string, WordButton>();
    private readonly Dictionary<char, GameObject> letterHeaders = new Dictionary<char, GameObject>(); // 字母分组标题
    
    protected override void Awake()
    {
        base.Awake();
        // 初始化对象池
        objectPool = new ObjectPool(wordProfab.gameObject, ObjectPool.CreatePoolContainer(transform, "WordPool"));
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        EventDispatcher.instance.OnRemoveNotePuzzle += RemoveBookWord;
        // 仅清理收藏满 48 小时的新词角标；进入/退出生词本不再清除角标，
        // 角标只在「点击该成语」或「收藏满 48 小时」时消失
        GameDataManager.Instance.UserData.PurgeExpiredNewNoteBooks();
        ShowNoteBook();
        headTitle.text = MultilingualManager.Instance.GetString("WordNewIdioms");
        AudioManager.Instance.PlaySoundEffect("ShowUI");
        
        EventDispatcher.instance.TriggerUpdateLayerCoin(false,true);
    }
    
    protected override void InitializeUIComponents()
    {
        closeBtn.AddVibraClickAction(OnCloseBtn); // 绑定关闭按钮事件
    }
    
    private void ShowNoteBook()
    {
        // 按拼音首字母 A-Z 排序（无拼音归入 #），每个字母分组前插入对应字母标题
        List<string> sortedWords = WordVocabularyManager.Instance.SortNoteBookByLetter(
            GameDataManager.Instance.UserData.GetWordVocabulary().UserNotes);

        int i = 1;
        int siblingIndex = 0;
        char currentLetter = '\0';
        foreach (var word in sortedWords)
        {
            char letter = WordVocabularyManager.Instance.GetPinyinFirstLetter(word);
            if (letter != currentLetter)
            {
                currentLetter = letter;
                GameObject header = GetOrCreateLetterHeader(letter);
                header.transform.SetSiblingIndex(siblingIndex++);
            }

            if (!NoteBooks.Keys.Contains(word))
            {
                // 从对象池获取奖励文字对象
                var wordButtonInstance = objectPool.GetObject<WordButton>(wordsVocabularyParent);
                wordButtonInstance.SetText(word,i,false);
                wordButtonInstance.transform.SetSiblingIndex(siblingIndex++);
                NoteBooks.Add(word,wordButtonInstance);
                i++;
            }
            else
            {
                NoteBooks[word].gameObject.SetActive(true);
                NoteBooks[word].SetText(word, i, false); // 复用词条时同步刷新 newtag 角标等显示状态
                NoteBooks[word].wordData.PageIndex= i;
                NoteBooks[word].transform.SetSiblingIndex(siblingIndex++);
                i++;
            }
        }
    }

    /// <summary>获取或创建一个字母分组标题（文案为对应大写字母）</summary>
    private GameObject GetOrCreateLetterHeader(char letter)
    {
        if (letterHeaders.TryGetValue(letter, out GameObject header) && header != null)
        {
            header.SetActive(true);
            return header;
        }

        header = new GameObject("LetterHeader_" + letter, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
        header.layer = wordsVocabularyParent.gameObject.layer;
        header.transform.SetParent(wordsVocabularyParent, false);

        Text text = header.GetComponent<Text>();
        if (headTitle != null)
        {
            text.font = headTitle.font;
        }
        text.fontSize = letterHeaderFontSize;
        text.fontStyle = FontStyle.Bold;
        text.color = letterHeaderColor;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = letter.ToString();

        LayoutElement layout = header.GetComponent<LayoutElement>();
        layout.preferredHeight = letterHeaderHeight;
        layout.minHeight = letterHeaderHeight;

        RectTransform rect = (RectTransform)header.transform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        float width = wordProfab != null ? ((RectTransform)wordProfab.transform).rect.width : 1115f;
        rect.sizeDelta = new Vector2(width, letterHeaderHeight);

        letterHeaders[letter] = header;
        return header;
    }

    private void RemoveBookWord(string str)
    {
        char letter = WordVocabularyManager.Instance.GetPinyinFirstLetter(str);
        if (NoteBooks.Keys.Contains(str))
        {
            // 从对象池获取奖励文字对象
            var wordButtonInstance = NoteBooks[str];
            NoteBooks.Remove(str);
            objectPool.ReturnObjectToPool(wordButtonInstance.GetComponent<PoolObject>());
        }

        // 该字母分组已无词条时，移除对应字母标题
        bool hasRemaining = false;
        foreach (var key in NoteBooks.Keys)
        {
            if (WordVocabularyManager.Instance.GetPinyinFirstLetter(key) == letter)
            {
                hasRemaining = true;
                break;
            }
        }
        if (!hasRemaining && letterHeaders.TryGetValue(letter, out GameObject header))
        {
            if (header != null)
            {
                header.SetActive(false);
                Destroy(header);
            }
            letterHeaders.Remove(letter);
        }

        // 按排序后的顺序重排 PageIndex，保持与详情页翻页一致
        int i = 0;
        foreach (var word in WordVocabularyManager.Instance.SortNoteBookByLetter(NoteBooks.Keys))
        {
            NoteBooks[word].wordData.PageIndex = ++i;
        }
    }

    private void OnCloseBtn()
    {
        base.Close(); // 隐藏面板
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        EventDispatcher.instance.OnRemoveNotePuzzle -= RemoveBookWord;
       
        if (NoteBooks.Count > 0)
        {
            foreach (var word in NoteBooks.ToList())
            {
                RemoveBookWord(word.Key);
            }
        }

        // 回收/销毁字母分组标题
        foreach (var header in letterHeaders.Values)
        {
            if (header != null)
            {
                header.SetActive(false);
                Destroy(header);
            }
        }
        letterHeaders.Clear();
    }
}




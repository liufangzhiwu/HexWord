using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class WordButton : MonoBehaviour
{
   [SerializeField] private Text wordText;
   [SerializeField] private Text desText;
   [SerializeField] private Button wordBtn;
   [SerializeField] private GameObject newTag; // 新收藏且未进入过生词本界面的新词角标
   public PuzzleData wordData=new PuzzleData();

   private void Awake()
   {
       InitButton();
   }

    private void OnEnable()
    {
        InitUI();
    }

    public void InitButton()
    {
        wordBtn.AddClickAction(ClickWord);
    }

    private void InitUI()
    {
        // bool isJan = GameDataManager.Instance.UserData.LanguageCode == "JS";
        //
        // if (desText != null)
        // {
        //     desText.gameObject.SetActive(isJan);
        // }
    }

   /// <param name="maxWordLength">本次列表中最多字数的成语；词条高度由列表排版决定，这里只用于字号</param>
   public void SetText(string str,int index,bool isVocabulary=true,int maxWordLength=0)
    {
        wordData.CurPuzzle = str;
        wordText.text = wordData.CurPuzzle;

        wordData.IsVocabularyPuzzle= isVocabulary;
        wordData.PageIndex= index;
        DictionaryEntry entry = WordVocabularyManager.Instance.GetEntry(str);

        if (entry != null)
        {
            desText.text = FitDescription(string.IsNullOrEmpty(entry.Definition) ? "" : entry.Definition);
        }

        if (newTag != null)
        {
            newTag.SetActive(GameDataManager.Instance.UserData.IsNewNoteBook(str));
        }
    }

    /// <summary>
    /// 将说明文本裁剪到 desText 自身宽度内：未超出则原样返回；
    /// 超出时保留能放下的最长前缀，并把末尾无法完整显示的部分替换为 "..."
    /// </summary>
    private string FitDescription(string text)
    {
        if (string.IsNullOrEmpty(text) || desText == null)
            return text;

        float maxWidth = desText.rectTransform.rect.width;
        if (maxWidth <= 0f)
            return text;

        const string ellipsis = "...";

        TextGenerationSettings settings = desText.GetGenerationSettings(Vector2.zero);
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        settings.generateOutOfBounds = true;
        settings.scaleFactor = 1f;

        TextGenerator generator = desText.cachedTextGeneratorForLayout;
        if (generator.GetPreferredWidth(text, settings) <= maxWidth)
            return text;

        for (int length = text.Length - 1; length > 0; length--)
        {
            string candidate = text.Substring(0, length).TrimEnd() + ellipsis;
            if (generator.GetPreferredWidth(candidate, settings) <= maxWidth)
                return candidate;
        }

        return ellipsis;
    }

    private void ClickWord()
    {
        // 点击词条即视为已查看：立即熄灭新收藏角标，并清掉该词的新收藏标记
        if (newTag != null) newTag.SetActive(false);
        GameDataManager.Instance.UserData.ClearNewNoteBook(wordData.CurPuzzle);

        bool isEnter = false;
      
        if (GameDataManager.Instance.UserData.levelMode is 1 or 3)
        {
            StageHexController.Instance.PuzzleData = wordData;
            isEnter = StageHexController.Instance.IsEnterVocabulary;
        }
        else
        {
            ChessStageController.Instance.PuzzleData = wordData;
            isEnter = ChessStageController.Instance.IsEnterVocabulary;
        }
        if (isEnter)
        {
            SystemManager.Instance.HidePanel(PanelType.LevelWordScreen,false);
            SystemManager.Instance.ShowPanel(PanelType.LevelWordDetail);
        }
        else
        {
            //UIManager.Instance.HidePanel(PanelName.WordVocabularyScreen,false);
            SystemManager.Instance.ShowPanel(PanelType.WordDetailScreen);
        }
    }
}

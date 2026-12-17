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
            desText.text = string.IsNullOrEmpty(entry.Definition)?"": entry.Definition;
        }
    }

    private void ClickWord()
    {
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

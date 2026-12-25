using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// 成就数据容器（支持加密存储与深拷贝）
/// </summary>
public class AchieveSaveDatas
{
    // ---------- 数据字段 ----------
    public List<AchieveSaveData> achieveSaveDatalist = new List<AchieveSaveData>();
    public List<AchieveSaveData> finishAchieveList = new List<AchieveSaveData>();

    /// <summary>
    /// 锦鲤成就组首（配置表 16 竞速 / 19 跃门）。
    /// 面板「进行中 / 已解锁 / 未解锁」三分表只按存档里有没有该行来分：
    /// 不补种的话，老玩家要等第一次晋级/完赛才会看到这两组成就，整组 6 个成就在面板里等于不存在。
    /// </summary>
    private static readonly int[] KoiGroupStartIds = { 16, 19 };

    // ---------- 文件路径 ----------
    private static string FilePath => Path.Combine(Application.persistentDataPath, "AchieveSaveDatas.json");

    // ---------- 深拷贝 ----------
    public AchieveSaveDatas Clone()
    {
        var clone = new AchieveSaveDatas();
        clone.finishAchieveList = new List<AchieveSaveData>();
        clone.achieveSaveDatalist = new List<AchieveSaveData>();
        foreach (var data in this.achieveSaveDatalist)
        {
            clone.achieveSaveDatalist.Add(data.Clone());
        }
        
        foreach (var data in this.finishAchieveList)
        {
            clone.finishAchieveList.Add(data.Clone());
        }
        
        return clone;
    }

    // ---------- 初始化 ----------
    public void InitData()
    {
        finishAchieveList = new List<AchieveSaveData>();
        achieveSaveDatalist = new List<AchieveSaveData>()
        {
            new AchieveSaveData()
            {
                achieveTypeId = 1, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 1
            },
            new AchieveSaveData()
            {
                achieveTypeId = 4, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 4
            },
            new AchieveSaveData()
            {
                achieveTypeId = 7, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 7
            },
            new AchieveSaveData()
            {
                achieveTypeId = 10, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 10
            },
            new AchieveSaveData()
            {
                achieveTypeId = 13, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 13
            },
            new AchieveSaveData()
            {
                achieveTypeId = 16, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 16
            },
            new AchieveSaveData()
            {
                achieveTypeId = 19, finishTime = null, iscliam = false, iscomplete = false, progressvalue = 0,
                startAchieveTypeId = 19
            },
        };
        EnsureKoiGroupsSeeded();
    }

    /// <summary>
    /// 补种锦鲤成就组首行（老存档升级路径）：组内任意一档已在进行中/已完成就跳过，可重复调用。
    /// </summary>
    private void EnsureKoiGroupsSeeded()
    {
        if (achieveSaveDatalist == null) achieveSaveDatalist = new List<AchieveSaveData>();
        if (finishAchieveList == null) finishAchieveList = new List<AchieveSaveData>();

        foreach (int startId in KoiGroupStartIds)
        {
            bool inGoing = achieveSaveDatalist.Exists(e => e.achieveTypeId >= startId && e.achieveTypeId <= startId + 2);
            bool inFinish = finishAchieveList.Exists(e => e.achieveTypeId >= startId && e.achieveTypeId <= startId + 2);
            if (inGoing || inFinish) continue;

            achieveSaveDatalist.Add(new AchieveSaveData
            {
                startAchieveTypeId = startId,
                achieveTypeId = startId,
                progressvalue = 0,
                iscliam = false,
                iscomplete = false
            });
        }
    }

    /// <summary>
    /// 使用另一个对象初始化（深拷贝）
    /// </summary>
    public void InitData(AchieveSaveDatas other)
    {
        if (other == null)
        {
            InitData();
            return;
        }
        // 使用深拷贝，避免引用传递
        var cloned = other.Clone();
        finishAchieveList = cloned.finishAchieveList;
        achieveSaveDatalist = cloned.achieveSaveDatalist.Count <=0 ? new List<AchieveSaveData>()
        {
            new AchieveSaveData(){achieveTypeId = 1,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 1},
            new AchieveSaveData(){achieveTypeId = 4,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 4},
            new AchieveSaveData(){achieveTypeId = 7,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 7},
            new AchieveSaveData(){achieveTypeId = 10,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 10},
            new AchieveSaveData(){achieveTypeId = 13,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 13},
            new AchieveSaveData(){achieveTypeId = 16,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 16},
            new AchieveSaveData(){achieveTypeId = 19,finishTime = null,iscliam = false,iscomplete =false,progressvalue =0,startAchieveTypeId = 19},
        } : cloned.achieveSaveDatalist;

        // ★ 老存档（没有锦鲤成就行）在这里补种：读档 / 云档覆盖都会走 InitData(other)
        EnsureKoiGroupsSeeded();
    }

    // ---------- 保存数据 ----------
    public void SaveData()
    {
        try
        {
            string json = JsonConvert.SerializeObject(this, Formatting.Indented);
            // 如果启用了加密，请替换为您的加密方法
            string encryptedJson = SecurityProvider.ProtectData(json); 
            File.WriteAllText(FilePath, encryptedJson, System.Text.Encoding.UTF8);
            Debug.Log($"成就数据保存成功: {FilePath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"保存成就数据失败: {e.Message}");
        }
    }

    // ---------- 加载数据 ----------
    public void LoadData()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                Debug.LogWarning("未找到成就数据文件，使用默认数据");
                InitData();
                return;
            }

            string encryptedJson = File.ReadAllText(FilePath, System.Text.Encoding.UTF8);
            string json = SecurityProvider.RestoreData(encryptedJson);

            if (!IsValidJson(json))
            {
                Debug.LogError("JSON格式无效，重置为默认数据");
                InitData();
                return;
            }

            var loadedData = JsonConvert.DeserializeObject<AchieveSaveDatas>(json);
            if (loadedData == null)
            {
                Debug.LogError("反序列化返回空对象，重置数据");
                InitData();
                return;
            }

            // 使用深拷贝赋值，确保独立
            InitData(loadedData);
            Debug.Log("成就数据加载成功");
        }
        catch (Exception e)
        {
            Debug.LogError($"加载成就数据异常: {e.Message}\n{e.StackTrace}");
            InitData();
        }
    }

    // ---------- JSON验证 ----------
    private bool IsValidJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            JToken.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }


    public void UpdateAchieveItemData(AchieveType chieveType,int progress)
    {
        AchieveType newAchieveType = chieveType;
        
        if(progress <=0) return;
        
        bool isexit = finishAchieveList.Exists(e => e.achieveTypeId == (int)chieveType);
        
        if (achieveSaveDatalist.Count <= 0&&!isexit)
        {
            achieveSaveDatalist.Add(new AchieveSaveData()
            {
                startAchieveTypeId = (int)newAchieveType,
                achieveTypeId = (int)newAchieveType,
                progressvalue = progress,
                iscliam = false,
                iscomplete = false
            });
        }
        else
        {

            for (int i = (int)chieveType; i <= (int)chieveType + 2; i++)
            {
                int index = i;
                bool findexit = finishAchieveList.Exists(e => e.achieveTypeId == (int)index);
                bool findnofinish = achieveSaveDatalist.Exists(e => e.achieveTypeId == (int)index&&e.iscomplete);
                if (!findexit&&!findnofinish)
                {
                    newAchieveType = (AchieveType)index;
                    break;
                }
            }
            
            AchieveSaveData curAchieveSaveData = achieveSaveDatalist.Find(achieve=>achieve.achieveTypeId == (int)newAchieveType);
            if (curAchieveSaveData != null)
            {
                if (AchievementManager.Instance == null)
                {
                    Debug.LogWarning("[Achieve] AchievementManager 尚未初始化，跳过本次成就累加");
                    return;
                }

                AchieveDataItem achieveDataItem = AchievementManager.Instance.GetAchieveItemById(newAchieveType);

                // ★ 配置表缺行（或表 ID 口径与代码不一致）时绝不能让通关流程崩：
                //   原来直接 achieveDataItem.needValue → NullReferenceException，异常沿
                //   CompleteStageRoutine 冒泡，整局结算中断（2026-12-14 组 ID 口径表踩到）。
                if (achieveDataItem == null)
                {
                    Debug.LogError($"[Achieve] 配置表缺少成就行 {(int)newAchieveType}（请求组 {chieveType}），本次累加已跳过");
                    return;
                }

                curAchieveSaveData.progressvalue += progress;
        
                int newProgress = curAchieveSaveData.progressvalue;

                if (curAchieveSaveData.progressvalue >= achieveDataItem.needValue)
                {
                    curAchieveSaveData.iscomplete = true;
                    curAchieveSaveData.finishTime = DateTime.Now.ToString();
                    curAchieveSaveData.progressvalue=achieveDataItem.needValue;
                }

                if (newProgress-achieveDataItem.needValue >= 0)
                {
                    newAchieveType=newAchieveType+1;

                    // ★ 组内三档都已达成但还没领奖时，上面循环会退回组首档，这里再 +1 就会补出一条重复的次档行
                    //   （老逻辑的隐患：DoubleHit 10000 次之后每答一次都会重复插一条；锦鲤跃门只要 200 次就可能踩到）。
                    //   补条目之前先判重，重复行会串掉面板进度与领奖。
                    if ((int)newAchieveType <= (int)chieveType + 2
                        && !achieveSaveDatalist.Exists(e => e.achieveTypeId == (int)newAchieveType))
                    {
                        achieveSaveDatalist.Add(new AchieveSaveData()
                        {
                            startAchieveTypeId = (int)newAchieveType,
                            achieveTypeId = (int)newAchieveType,
                            progressvalue = newProgress,
                            iscliam = false,
                            iscomplete = false
                        });
                    }
                }
            }
            else
            {
                bool isnexit = finishAchieveList.Exists(e => e.achieveTypeId == (int)chieveType);
                if (isnexit) return;
                
                if ((int)newAchieveType <= (int)chieveType + 2)
                {
                    achieveSaveDatalist.Add(new AchieveSaveData()
                    {
                        startAchieveTypeId = (int)newAchieveType,
                        achieveTypeId = (int)newAchieveType,
                        progressvalue = progress,
                        iscliam = false,
                        iscomplete = false
                    });
                }
            }
        }
    }

    public void ClaimAchieveItemData(AchieveType achieveType)
    {
        AchieveSaveData curAchieveSaveData = achieveSaveDatalist.Find(achieve=>achieve.achieveTypeId == (int)achieveType);

        // 行已被领走 / 存档与界面状态不同步时，直接忽略，避免连点或旧界面拿到 null 后 NRE
        if (curAchieveSaveData == null) return;
      
        if ( curAchieveSaveData.iscomplete&&!curAchieveSaveData.iscliam)
        {
            curAchieveSaveData.iscliam = true;
            AchievementManager.Instance.AddAvatarFrameItems(AvatarUnlockType.Achieved,(int)achieveType);
        }

        bool isexit = finishAchieveList.Exists(e => e.achieveTypeId == (int)achieveType);
        
        if (!isexit)
        {
            finishAchieveList.Add(curAchieveSaveData.Clone());
        }
       
        achieveSaveDatalist.Remove(curAchieveSaveData);
    }

    /// <summary>
    /// 取 <see cref="achieveSaveDatalist"/> 中第一条「已完成未领奖（iscomplete && !iscliam）」的成就类型 ID；
    /// 与 <see cref="AchievementManager.InitFinishAchieveTable"/> 的弹出顺序/口径保持一致，无则返回 -1。
    /// </summary>
    public int GetFirstCompletedUnclaimedAchieveId()
    {
        if (achieveSaveDatalist == null) return -1;
        foreach (var e in achieveSaveDatalist)
        {
            if (e != null && e.iscomplete && !e.iscliam)
                return e.achieveTypeId;
        }
        return -1;
    }

    // ==================== GM 调试：整组累计次数直接设为指定值 ====================

    /// <summary>
    /// GM：读取某组累计型成就（组首 startType，三档 startType..startType+2）当前的累计总次数。
    /// 取组内未归档档 progressvalue 的最大值；已归档（finishAchieveList）档按配置 needValue 计。
    /// </summary>
    public int DebugGetAchieveGroupProgress(AchieveType startType)
    {
        int startId = (int)startType;
        int max = 0;

        if (achieveSaveDatalist != null)
        {
            foreach (var e in achieveSaveDatalist)
            {
                if (e == null || e.achieveTypeId < startId || e.achieveTypeId > startId + 2) continue;
                if (e.progressvalue > max) max = e.progressvalue;
            }
        }

        if (finishAchieveList != null && AchievementManager.Instance != null)
        {
            foreach (var e in finishAchieveList)
            {
                if (e == null || e.achieveTypeId < startId || e.achieveTypeId > startId + 2) continue;
                AchieveDataItem item = AchievementManager.Instance.GetAchieveItemById((AchieveType)e.achieveTypeId);
                if (item != null && item.needValue > max) max = item.needValue;
            }
        }
        return max;
    }

    /// <summary>
    /// GM：把某组累计型成就的「累计总次数」直接设为 totalCount（覆盖原值，不是累加）。
    /// 语义等价于「从 0 累计 totalCount 次」按配置阈值（needValue）还原三档状态：
    ///   · 已归档（finishAchieveList）的档位保持不动，不撤销已完成/已领奖记录；
    ///   · 组内未归档的行先全部清掉，再按档依次重建：
    ///       达到阈值的档 → iscomplete=true、progressvalue=needValue（待拼字结算页弹横幅后归档）；
    ///       首个未达标的档 → progressvalue=totalCount、iscomplete=false，更后的档不建档。
    /// 例（晋级 10/100/1000）：设 9 → 1 档 9/10 进行中；设 10 → 1 档完成、2 档 10/100 进行中；
    ///   设 250 → 1/2 档完成、3 档 250/1000 进行中；设 1000 → 三档全部完成。
    /// </summary>
    public void DebugSetAchieveGroupProgress(AchieveType startType, int totalCount)
    {
        if (AchievementManager.Instance == null) return;

        if (totalCount < 0) totalCount = 0;
        int startId = (int)startType;

        // 清掉该组未归档的行（按新值重建：达标则完成、不达标则回到进行中）
        if (achieveSaveDatalist != null)
            achieveSaveDatalist.RemoveAll(e => e != null && e.achieveTypeId >= startId && e.achieveTypeId <= startId + 2);

        for (int t = 0; t < 3; t++)
        {
            AchieveType type = (AchieveType)(startId + t);

            // 已归档档位不动，避免重复建档串掉「已完成成就」列表
            if (finishAchieveList != null && finishAchieveList.Exists(e => e != null && e.achieveTypeId == (int)type))
                continue;

            AchieveDataItem item = AchievementManager.Instance.GetAchieveItemById(type);
            if (item == null) continue;
            int need = Mathf.Max(1, item.needValue);

            if (totalCount >= need)
            {
                achieveSaveDatalist.Add(new AchieveSaveData
                {
                    startAchieveTypeId = startId,
                    achieveTypeId = (int)type,
                    progressvalue = need,
                    iscomplete = true,
                    iscliam = false,
                    finishTime = DateTime.Now.ToString()
                });
            }
            else
            {
                achieveSaveDatalist.Add(new AchieveSaveData
                {
                    startAchieveTypeId = startId,
                    achieveTypeId = (int)type,
                    progressvalue = totalCount,
                    iscomplete = false,
                    iscliam = false
                });
                break;
            }
        }
    }

}

/// <summary>
/// 单个成就任务数据
/// </summary>
public class AchieveSaveData
{
    public int startAchieveTypeId;
    public int achieveTypeId;
    public int progressvalue;
    public bool iscliam;
    public bool iscomplete;
    public string finishTime;


    public AchieveSaveData Clone()
    {
        return new AchieveSaveData
        {
            startAchieveTypeId = this.startAchieveTypeId,
            achieveTypeId = this.achieveTypeId,
            progressvalue = this.progressvalue,
            iscliam = this.iscliam,
            iscomplete = this.iscomplete,
            finishTime=this.finishTime
        };
    }
}

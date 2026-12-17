import { SDKHandler } from './SDKHandler'
import { BusinessError, emitter } from '@kit.BasicServicesKit';
import { AdPlayerPromptActionClass, NativeAds, SplashAds, RollAd, BannerAd } from './AdPlayer'
import { hilog } from '@kit.PerformanceAnalysisKit';
import { ComponentContent } from '@kit.ArkUI';
import { advertising, identifier } from '@kit.AdsKit';
import json from '@ohos.util.json';
import { gamePlayer } from '@kit.GameServiceKit';
import { JSON } from '@kit.ArkTS';
import { iap } from '@kit.IAPKit';
import { notificationManager } from '@kit.NotificationKit';
import { AbilityLifecycleCallback, common } from '@kit.AbilityKit';
import { Tuanjie } from 'OHKitSdk/src/main/ets/components/sdk/TuanjieNative';
import { SendOAID } from 'OHKitSdk/src/main/ets/components/sdk/SendOAID';

export enum AdType {
  Splash = 1,
  Native = 3,
  Reward = 7,
  Banner = 8,
  Interstitial = 12,
  cinema = 60,
}

export class SDKManager {

  // ============================================================
  // ★ 新增：UIAbility 生命周期注册标记
  // ============================================================
  private static _lifecycleRegistered: boolean = false;

  static async Login_SDK(_accountInfo: string, _showLoginDialog: boolean, _loginPanelType: number, _forceAuthorization: boolean, _forceLogin: boolean): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleLogin(_accountInfo, _showLoginDialog, _loginPanelType, _forceAuthorization, _forceLogin, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["Login", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async Logout_SDK(): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleLogout(globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["Logout", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async Login_Verify(thirdUserInfoJson: string): Promise<Array<string>> {
    let request: gamePlayer.ThirdUserInfo = JSON.parse(thirdUserInfoJson) as gamePlayer.ThirdUserInfo
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleVerifyCheck(request, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["Login_Verify", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async Login_Bind(_thirdOpenId: string, _teamPlayerId: string): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleBindPlayer(_thirdOpenId, _teamPlayerId, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["Login_Bind", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async Login_UnBind(_thirdOpenId: string, _teamPlayerId: string): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleUnBindPlayer(_thirdOpenId, _teamPlayerId, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["Login_UnBind", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async GamePlayer_SavePlayerRole(gSKPlayerRoleJson: string): Promise<Array<string>> {
    let gSKPlayerRole: gamePlayer.GSKPlayerRole = JSON.parse(gSKPlayerRoleJson) as gamePlayer.GSKPlayerRole;
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleGamePlayerSave(gSKPlayerRole, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["SavePlayerRole", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static onPlayerChangedEventCallback(result: gamePlayer.PlayerChangedResult) {
    hilog.info(0x0001, "SDKKit", `onPlayerChangedEventCallback`);
    if (result.event === gamePlayer.PlayerChangedEvent.SWITCH_GAME_ACCOUNT) {
      let event: emitter.InnerEvent = {
        eventId: 2,
        priority: emitter.EventPriority.LOW
      };
      let data = new Map<string, Object>();
      data.set("changedEvent", 0);
      data.set("resultInfo", result.resultInfo);
      let eventData: emitter.EventData = { data };
      emitter.emit(event, eventData);
    }
  }

  static EnablePlayerChangedEvent(): Array<string> {
    try {
      gamePlayer.on('playerChanged', SDKManager.onPlayerChangedEventCallback);
      let resultData = "{\"ReceivedPlayerChangeEvent\":\"1\"}";
      let result: Array<string> = ["PlayerOnOff", resultData];
      return result;
    } catch (error) {
      let err = error as BusinessError;
      hilog.error(0x0000, 'SDKKit', `Failed to EnablePlayerChangedEvent. Code: ${err.code}, message: ${err.message}`);
      let errorMsg: string = JSON.stringify(err);
      let result: Array<string> = [errorMsg];
      return result;
    }
  }

  static DisablePlayerChangedEvent(): Array<string> {
    try {
      gamePlayer.off('playerChanged');
      let resultData = "{\"ReceivedPlayerChangeEvent\":\"0\"}";
      let result: Array<string> = ["PlayerOnOff", resultData];
      return result;
    } catch (error) {
      let err = error as BusinessError;
      hilog.error(0x0000, 'SDKKit', `Failed to DisablePlayerChangedEvent. Code: ${err.code}, message: ${err.message}`);
      let errorMsg: string = JSON.stringify(err);
      let result: Array<string> = [errorMsg];
      return result;
    }
  }

  static async GamePlayer_Init(): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleGamePlayerInit(globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["GamePlayerInit", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async GamePerformance_Init(_bundleName: string, _appVersion: string, _messageType: number): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleGamePerformanceInit(_bundleName, _appVersion, _messageType).then((data: string) => {
        let result: Array<string> = ["GamePerformance_Init", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async GamePerformance_Update(_messageType: number, _extra: string): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleGamePerformanceUpdate(_messageType, _extra).then((data: string) => {
        let result: Array<string> = ["GamePerformance_Update", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async IAP_Init(): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleInitIAP(globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["IAP_Init", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async IAP_QueryProducts(storeType: string, storeIdList: string[]): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleQueryIAPList(storeType, storeIdList, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["IAP_QueryProducts", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async IAP_Purchase(purchaseParameterJson: string): Promise<Array<string>> {
    let purchaseInfo: iap.PurchaseParameter = JSON.parse(purchaseParameterJson) as iap.PurchaseParameter;
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleStartPurchase(purchaseInfo, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["IAP_Purchase", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async IAP_ConsumePurchase(finishPurchaseParameterJson: string): Promise<Array<string>> {
    let finishPurchaseInfo: iap.FinishPurchaseParameter = json.parse(finishPurchaseParameterJson) as iap.FinishPurchaseParameter;
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleConsumePurchase(finishPurchaseInfo, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["IAP_ConsumePurchase", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async IAP_QueryOwnedPurchases(queryPurchasesParameterJson: string): Promise<Array<string>> {
    let purchaseInfo: iap.QueryPurchasesParameter = json.parse(queryPurchasesParameterJson) as iap.QueryPurchasesParameter;
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleCheckOwnedPurchases(purchaseInfo, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["IAP_QueryOwnedPurchases", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  /**
   * 广告请求前补 OAID 的兜底（Unity 传来的 oaid 可能是空串）。
   *
   * 背景：Unity 侧 Ads_harmony._uniqueId 只在 SDK Init 时读一次 oaid.txt，
   * 而那一刻本文件的 SendOAID 还没把 OAID 写进文件（要等授权回调之后），
   * 所以全屏广告（激励/插屏）请求会一路带着空 oaid 到 AdsKit，只能走非个性化出价。
   *
   * 取值顺序：SendOAID 缓存 → 向系统取一次。
   * 全程不抛异常：取不到就返回空串，AdsKit 允许无 OAID 请求。
   *
   * 注意：这里刻意不收 AdRequestParams/Advertisement 的 oaid 当入参 ——
   * 当前 SDK 的 @ohos.advertising.d.ts 里 AdRequestParams 并没有声明 oaid，
   * 把该字段作为表达式传参会触发编译错误（Type 'number'/'Object' is not assignable
   * to type 'string'）。赋值不受影响，读值统一走这里。
   */
  private static async resolveOaid(): Promise<string> {
    // ① SendOAID 缓存（授权成功后由 getOAID 写入，形如 xxxxxxxx-xxxx-...）
    const cached: string = SendOAID.oaid;
    if (cached != null && cached.indexOf('-') > 0 &&
        cached !== '00000000-0000-0000-0000-000000000000') {
      return cached;
    }

    // ② 缓存无效（还没取过 / 取失败写了错误文案），向系统再取一次
    try {
      const oaid: string = await identifier.getOAID();
      if (oaid != null && oaid !== '00000000-0000-0000-0000-000000000000') {
        SendOAID.oaid = oaid;   // 回写缓存，同一会话内后续请求不再调系统接口
        hilog.info(0x0000, 'SDKKit', 'resolveOaid: 已补 OAID');
        return oaid;
      }
      hilog.warn(0x0000, 'SDKKit', 'resolveOaid: OAID 为空或全零，按非个性化请求');
    } catch (error) {
      const e = error as BusinessError;
      hilog.warn(0x0000, 'SDKKit', `resolveOaid 失败: ${e.code}, ${e.message}`);
    }

    return '';
  }

  /**
   * ★ 激励视频预加载/瀑布流（v4.2）：把 Unity 请求 JSON 里带的 reqTag 原样回填进回包，
   *   三层广告位（A1/A2/A3）并发请求时 C# 侧靠它把回包和请求对上。
   *   未带 reqTag 的旧调用（插屏等）回包格式完全不变；AdsKit 会忽略请求里的多余字段 reqTag。
   */
  private static withReqTag(data: string, reqTag: string): string {
    if (reqTag.length === 0 || !data) {
      return data;
    }
    try {
      let obj: ESObject = JSON.parse(data) as ESObject;
      obj.reqTag = reqTag;
      return JSON.stringify(obj);
    } catch (e) {
      hilog.error(0x0000, 'SDKKit', `withReqTag parse failed: ${data}`);
      return data;
    }
  }

  static async AdsLoad(adParamJson: string, adOptionsJson: string): Promise<Array<string>> {
    let reqTag: string = '';
    try {
      let reqRaw: ESObject = JSON.parse(adParamJson) as ESObject;
      let tagRaw: ESObject = reqRaw.reqTag;
      if (tagRaw !== undefined && tagRaw !== null) {
        reqTag = tagRaw as string;
      }
    } catch (e) {
      reqTag = '';
    }

    let adParam: advertising.AdRequestParams = JSON.parse(adParamJson) as advertising.AdRequestParams;
    let adOptions: advertising.AdOptions = json.parse(adOptionsJson) as advertising.AdOptions;

    // ★ 请求前补 OAID（Unity 侧可能传空串）
    adParam.oaid = await SDKManager.resolveOaid();

    return new Promise((resolve) => {
      SDKHandler.getInstance().handleAdsLoad(adParam, adOptions, globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["AdsLoad", SDKManager.withReqTag(data, reqTag)];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = ["AdsLoad", SDKManager.withReqTag(errorMsg, reqTag)];
        resolve(result);
      });
    });
  }

  // ============================================================
  // ★ 横幅开关状态（用 AppStorage 共享，BannerAd 拉取失败自动关闭时由组件侧复位）
  // ============================================================
  private static readonly BANNER_SHOWING_KEY: string = 'BannerShowing';

  /**
   * 横幅：取 OAID → 同步参数给页面里的 BannerAd 组件 → 打开 BannerShowing 开关。
   * 也就是说"加载"即"展示"（Unity 侧的 ShowBanner 就调这里），没有单独的 ShowBanner 了。
   */
  static async LoadBanner(adParamJson: string, adOptionsJson: string, displayOptionsJson: string): Promise<Array<string>> {
    // parse Json
    let adParam: advertising.AdRequestParams = JSON.parse(adParamJson) as advertising.AdRequestParams;
    let adOptions: advertising.AdOptions = json.parse(adOptionsJson) as advertising.AdOptions;
    let displayOptions: advertising.AdDisplayOptions = json.parse(displayOptionsJson) as advertising.AdDisplayOptions;

    // ★ 用 await 等 OAID 回来再请求：如果写成 getOAID().then(...)，赋值可能晚于
    //   BannerAd 组件发起广告请求，广告位拿到的还是空 oaid。
    try {
      const data: string = await identifier.getOAID();
      adParam.oaid = data;
      hilog.info(0x0000, 'SDKKit', '%{public}s', `Succeeded in getting adsIdentifierInfo by promise`);
    } catch (error) {
      let e = error as BusinessError;
      hilog.error(0x0000, 'SDKKit', '%{public}s',
        `Failed to get adsIdentifierInfo, code: ${e.code}, message: ${e.message}`);
    }

    // ★ 横幅是页面内组件（entry/pages/Index.ets 的根 Stack 里挂了 BannerAd），
    //   这里只负责同步参数 + 打开开关，不再 ShowAdsWindow：
    //   AutoAdComponent 放进 CustomDialog(ComponentContent) 真机会请求失败。
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleBannerLoad(adParam, adOptions, displayOptions,
        globalThis.AbilityContext as common.UIAbilityContext).then((data: string) => {
        let result: Array<string> = ["AdsLoad", data];
        // 参数先落到 AppStorage，再打开开关，避免组件用上一次的旧 adId 发请求
        AppStorage.setOrCreate(SDKManager.BANNER_SHOWING_KEY, true);
        hilog.info(0x0000, 'SDKKit', `LoadBanner 参数已同步: adId=${adParam?.adId}, adType=${adParam?.adType}`);
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  /**
   * 关闭横幅：只把 BannerShowing 置 false，页面里的 BannerAd 组件会自己隐藏。
   * （横幅不再是对话框，不存在关闭失败的问题）
   */
  static async HideBanner(): Promise<Array<string>> {
    if (AppStorage.get<boolean>(SDKManager.BANNER_SHOWING_KEY) === true) {
      AppStorage.setOrCreate(SDKManager.BANNER_SHOWING_KEY, false);
      hilog.info(0x0000, 'SDKKit', 'HideBanner: 横幅已关闭');
    } else {
      hilog.info(0x0000, 'SDKKit', 'HideBanner: 横幅未在展示，跳过');
    }
    return new Promise((resolve) => {
      let result: Array<string> = ["AdsHide", "{\"code\":\"" + 0 + "\",\"message\":\"" + "hide Banner advertising success" + "\"}"];
      resolve(result);
    });
  }

  /**
   * 请求 APP_TRACKING_CONSENT（广告追踪 / OAID）系统授权框。
   * 弹出时机由 Unity 侧 AdTrackingManager 控制（引导页点"继续"后才调用）。
   * 允许/拒绝都会由 SendOAID 通过 TuanjieSendMessage('PushMessageReceiver',
   * 'OnOAIDClosedSignal', '1'/'0') 回传给 Unity（埋点与关引导页在 Unity 侧统一处理）。
   */
  static async RequestTrackingConsent(): Promise<Array<string>> {
    hilog.info(0x0000, 'SDKKit', 'RequestTrackingConsent: 请求广告追踪授权');

    // 不 await：权限框是模态交互，等玩家点了才 resolve；
    // 结果统一由 SendOAID 走 TuanjieSendMessage('PushMessageReceiver','OnOAIDClosedSignal') 回传。
    // 这里要像其它桥接方法一样返回 Array<string>，否则宿主端会报
    // "Error occurred while calling callback=SDKManager.RequestTrackingConsent"。
    SendOAID.RequestOAID();

    return ["AdsTrackingConsent", "requested"];
  }

  /**
   * 静默查询 APP_TRACKING_CONSENT 当前是否已授予（bug34）。
   * 只读核对：用 checkAccessTokenSync，**任何情况下都不会弹系统框**，也绝不走
   * requestPermissionOnSetting 那个带开关的二次授权弹窗。
   * （注意：以前用的 requestPermissionsFromUser 在权限未决时会直接弹框，已废弃。）
   * 结果由 SendOAID 经 TuanjieSendMessage('PushMessageReceiver', 'OnOAIDQueryResult', state) 回传：
   *   '1' 已授权 / '0' 未授权 / '-1' 无法判定（异常，Unity 不写存档）。
   */
  static async QueryTrackingConsent(): Promise<Array<string>> {
    hilog.info(0x0000, 'SDKKit', 'QueryTrackingConsent: 静默查询广告追踪授权状态');
    return SendOAID.QueryTrackingConsentAndReport();
  }

  /**
   * 设置页「关联应用」入口：无条件拉起「当前应用广告关联设置」弹窗（带开关）。
   * 已开启 / 已关闭都会弹；玩家关闭弹窗后按最新授权状态回包
   *（TuanjieSendMessage('PushMessageReceiver','OnOAIDClosedSignal','1'/'0')）。
   */
  static async OpenTrackingSettings(): Promise<Array<string>> {
    hilog.info(0x0000, 'SDKKit', 'OpenTrackingSettings: 打开广告关联权限设置');
    return SendOAID.OpenTrackingSettings();
  }

  static async LoadAdWithMultiSlots(adParamsJson: string, adOptionsJson: string): Promise<Array<string>> {
    let adParams: advertising.AdRequestParams[] = JSON.parse(adParamsJson) as advertising.AdRequestParams[];
    let adOptions: advertising.AdOptions = json.parse(adOptionsJson) as advertising.AdOptions;

    // ★ 请求前补 OAID（Unity 侧可能传空串）：整批广告位共用一次取值结果
    const resolvedOaid: string = await SDKManager.resolveOaid();
    if (resolvedOaid.length > 0) {
      for (let i = 0; i < adParams.length; i++) {
        adParams[i].oaid = resolvedOaid;
      }
    }

    return new Promise((resolve) => {
      SDKHandler.getInstance().handleMultiSlotsAdLoad(adParams, adOptions, globalThis.AbilityContext as common.UIAbilityContext).then((data: string) => {
        let result: Array<string> = ["AdsLoad", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async AdsShow(advertisementJson: string, adDisplayOptionsJson: string): Promise<Array<string>> {
    let ad: advertising.Advertisement = JSON.parse(advertisementJson) as advertising.Advertisement;
    let displayOptions: advertising.AdDisplayOptions = json.parse(adDisplayOptionsJson) as advertising.AdDisplayOptions;

    // ★ 展示前再补一次 OAID：加载与展示之间可能刚完成授权，缓存里已有有效值
    ad.oaid = await SDKManager.resolveOaid();

    return new Promise((resolve) => {
      SDKHandler.getInstance().handleAdsShow(ad, displayOptions, globalThis.AbilityContext as common.UIAbilityContext).then((data: string) => {
        let result: Array<string> = ["AdsShow", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async ShowSplashAd(advertisementJson: string, displayOptionsJson: string, text: string, subText: string): Promise<Array<string>> {
    let ad: advertising.Advertisement = JSON.parse(advertisementJson) as advertising.Advertisement;
    let displayOptions: advertising.AdDisplayOptions = json.parse(displayOptionsJson) as advertising.AdDisplayOptions;

    SDKManager.ShowAdsWindow();

    return new Promise((resolve) => {
      SDKHandler.getInstance().handleShowSplashAds(ad, displayOptions, text, subText).then((data: string) => {
        let result: Array<string> = ["AdsShow", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async ShowNativeAds(advertisementsJson: string, displayOptionsJson: string): Promise<Array<string>> {
    let ads: advertising.Advertisement[] = JSON.parse(advertisementsJson) as advertising.Advertisement[];
    let displayOptions: advertising.AdDisplayOptions = json.parse(displayOptionsJson) as advertising.AdDisplayOptions;

    SDKManager.ShowAdsWindow();

    return new Promise((resolve) => {
      SDKHandler.getInstance().handleShowNativeAds(ads, displayOptions).then((data: string) => {
        let result: Array<string> = ["AdsShow", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async ShowRollAd(advertisementsJson: string, displayOptionsJson: string, countdownText: string,
    videoName: string, imageName: string): Promise<Array<string>> {
    let ad: advertising.Advertisement = JSON.parse(advertisementsJson) as advertising.Advertisement;
    let displayOptions: advertising.AdDisplayOptions = json.parse(displayOptionsJson) as advertising.AdDisplayOptions;

    return new Promise((resolve) => {
      SDKHandler.getInstance()
        .handleShowRollAds(ad, displayOptions, countdownText, videoName, imageName)
        .then((data: string) => {
          let result: Array<string> = ["AdsShow", data];
          resolve(result);
          SDKManager.ShowAdsWindow();
          AppStorage.setOrCreate('ShowRollAd', Visibility.Visible);
        })
        .catch((error: BusinessError) => {
          let errorMsg: string = JSON.stringify(error);
          let result: Array<string> = [errorMsg];
          resolve(result);
        });
    });
  }

  static async Push_GetToken(): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handlePushGetToken().then((data: string) => {
        let result: Array<string> = ["Push_GetToken", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async RequestEnableNotification(): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handleRequestEnableNotification(globalThis.AbilityContext).then((data: string) => {
        let result: Array<string> = ["RequestEnableNotification", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }

  static async PublishNotification(currId: number, title: string, text: string, additionalText: string): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKHandler.getInstance().handlePublishNotification(currId, title, text, additionalText).then((data: string) => {
        let result: Array<string> = ["PublishNotification", data];
        resolve(result);
      }).catch((error: BusinessError) => {
        let errorMsg: string = JSON.stringify(error);
        let result: Array<string> = [errorMsg];
        resolve(result);
      });
    });
  }


  static async CancelNotification(selectedId: number, currId: number): Promise<Array<string>> {
    return new Promise((resolve) => {
      SDKManager.OpenNotificationSettings();
      /* SDKHandler.getInstance().handleCancelNotification(selectedId, currId).then((data: string) => {
         let result: Array<string> = ["CancelNotification", data];
         resolve(result);
       }).catch((error: BusinessError) => {
         let errorMsg: string = JSON.stringify(error);
         let result: Array<string> = [errorMsg];
         resolve(result);
       });*/
    });
  }

  // ============================================================
  // ★ 打开通知设置面板（走 SDKHandler，会置 _isWaitingForSettingsClosed = true）
  // ============================================================
  static async OpenNotificationSettings(): Promise<Array<string>> {
    return new Promise((resolve) => {
      try {
        const context = getContext() as common.UIAbilityContext;
        if (!context) {
          hilog.error(0x0000, 'SDKKit', 'OpenNotificationSettings: context is null');
          let result: Array<string> = ["OpenNotificationSettings", JSON.stringify({ success: false, errorMsg: 'context null' })];
          resolve(result);
          return;
        }

        hilog.info(0x0000, 'SDKKit', 'OpenNotificationSettings: 通过 SDKHandler 打开');

        // ★ 走 SDKHandler，它会设置 _isWaitingForSettingsClosed = true
        SDKHandler.getInstance().handleOpenNotificationSettings(context).then((data: string) => {
          hilog.info(0x0000, 'SDKKit', 'OpenNotificationSettings result: ' + data);
          let result: Array<string> = ["OpenNotificationSettings", data];
          resolve(result);
        }).catch((error: BusinessError) => {
          hilog.error(0x0000, 'SDKKit',
            `OpenNotificationSettings failed: code=${error.code}, msg=${error.message}`);
          let result: Array<string> = [JSON.stringify(error)];
          resolve(result);
        });
      } catch (error) {
        let err = error as BusinessError;
        hilog.error(0x0000, 'SDKKit',
          `OpenNotificationSettings catch: code=${err.code}, msg=${err.message}`);
        let result: Array<string> = [JSON.stringify(err)];
        resolve(result);
      }
    });
  }


  // ============================================================
  // ★ 页面重新获得焦点（供 UI 组件的 onFocus 调用）
  //
  // 鸿蒙支付收银台 / 系统弹窗都是模态的 UIExtension，关闭后
  // 主窗口不一定会再给 onForeground / windowStage RESUMED，
  // 所以游戏侧既收不到「回到前台」，也可能收不到支付结果回调，
  // 表现就是「从付款页返回游戏后整个界面卡住」。
  // 页面 onFocus 是这种情况下唯一稳定能拿到的事件，这里把它转给游戏侧，
  // 由商店层对"进行中的支付"做一次收口（见 Shop_harmony.OnWindowFocusGained）。
  // ============================================================
  static OnWindowFocusGained(): void {
    try {
      hilog.info(0x0000, 'SDKKit', '[Focus] 页面重新获得焦点，通知游戏侧收口');
      Tuanjie.TuanjieSendMessage('PushMessageReceiver', 'OnWindowFocusGained', '1');
    } catch (e) {
      hilog.error(0x0000, 'SDKKit', `[Focus] TuanjieSendMessage 失败: ${JSON.stringify(e)}`);
    }
  }

  // ============================================================
  // ★ 系统返回手势（侧滑返回 / 返回键）转发给 Unity
  //
  // 调用链：
  //   entry/pages/Index.ets  TuanjiePlayer.onBackPress()
  //     → SDKManager.NotifyBackGesture()
  //       → TuanjieSendMessage('PushMessageReceiver', 'OnBackGestureSignal', '1')
  //         → C# PushMessageReceiver.OnBackGestureSignal()
  //           → BackGestureRouter.HandleBackGesture()（与安卓返回键同一套分流逻辑）
  //
  // 页面 onBackPress 返回 true，系统默认的「退出应用」被吃掉，
  // 是否真的退出由游戏内的 QuitPanel 决定。
  // ============================================================
  // 返回 true 表示已成功交给 Unity（页面据此吃掉系统默认退出）；
  // 返回 false 表示桥接不可用（例如引擎尚未启动），由页面交回系统处理，避免"侧滑完全无反应"。
  static NotifyBackGesture(): boolean {
    try {
      hilog.info(0x0000, 'SDKKit', '[Back] 收到系统返回手势，转发给 Unity');
      Tuanjie.TuanjieSendMessage('PushMessageReceiver', 'OnBackGestureSignal', '1');
      return true;
    } catch (e) {
      hilog.error(0x0000, 'SDKKit', `[Back] TuanjieSendMessage 失败: ${JSON.stringify(e)}`);
      return false;
    }
  }

  // ============================================================
  // ★ 通知设置面板关闭（供 UI 组件的 onFocus 调用）
  // ============================================================
  static OnNotificationSettingsClosed(): void {
    hilog.info(0x0000, 'SDKKit', 'OnNotificationSettingsClosed 被 UI 调用');

    SDKHandler.getInstance().handleOnSettingsClosed().then((data: string) => {
      hilog.info(0x0000, 'SDKKit', 'OnNotificationSettingsClosed result: ' + data);
    }).catch((error: BusinessError) => {
      hilog.error(0x0000, 'SDKKit',
        `OnNotificationSettingsClosed failed: code=${error.code}, msg=${error.message}`);
    });
  }

/*  // 在 SDKManager 类中新增
  static async OpenNotificationSettings(): Promise<Array<string>> {
    return new Promise((resolve) => {
      try {
        const context = getContext() as common.UIAbilityContext;
        if (!context) {
          hilog.error(0x0000, 'SDKKit', 'OpenNotificationSettings: context is null');
          let result: Array<string> = ["OpenNotificationSettings", JSON.stringify({ success: false, errorMsg: 'context null' })];
          resolve(result);
          return;
        }

        // ★ 打开设置前先注册生命周期回调
        //SDKManager.RegisterLifecycleOnce(context);

        hilog.info(0x0000, 'SDKKit', 'OpenNotificationSettings: opening...');
        notificationManager.openNotificationSettings(context).then(() =>
        {
          hilog.info(0x0000, 'SDKKit', 'OpenNotificationSettings success');
          let result: Array<string> = ["OpenNotificationSettings", JSON.stringify({ success: true })];
          resolve(result);
        }).catch((error: BusinessError) => {
          hilog.error(0x0000, 'SDKKit', `OpenNotificationSettings failed: code=${error.code}, msg=${error.message}`);
          let errorMsg: string = JSON.stringify(error);
          let result: Array<string> = [errorMsg];
          resolve(result);
        });
      } catch (error) {
        let err = error as BusinessError;
        hilog.error(0x0000, 'SDKKit', `OpenNotificationSettings catch: code=${err.code}, msg=${err.message}`);
        let errorMsg: string = JSON.stringify(err);
        let result: Array<string> = [errorMsg];
        resolve(result);
      }
    });
  }*/


  static ShowAdsWindow() {
    hilog.info(0x0001, "SDKHandler", "Trigger Create Custom Dialog");
    AdPlayerPromptActionClass.setContext(globalThis.UIContext);
    let contentNode: ComponentContent<Object> =
      new ComponentContent(globalThis.UIContext, wrapBuilder(buildAdDialog));
    AdPlayerPromptActionClass.setContentNode(contentNode);
    AdPlayerPromptActionClass.setOptions(Object({
      alignment: DialogAlignment.Center,
    }));
    AdPlayerPromptActionClass.openDialog()
  }
}

@Builder
function buildAdDialog() {
  Column() {
    RollAd()
    SplashAds()
    NativeAds()
  }.backgroundColor(Color.Transparent).position({ bottom: 0 })
  .onDisAppear(() => {
    AppStorage.setOrCreate('ShowRollAd', Visibility.None);
  });
}
// Ads on the iPhone through Unity LevelPlay (the IronSourceSDK pod with the Unity Ads adapter, added by
// Editor/IOSBuild.cs), the same two ad units and the same events as Plugins/Android/BBAds.java:
//   inter_closed, reward_earned, reward_closed, reward_unavailable  → UnitySendMessage("Board Battles", "OnAdEvent")
// Built without the pod (a test of the Xcode project), every call answers "no ad".
#import <UIKit/UIKit.h>
#if __has_include(<IronSource/IronSource.h>)
#import <IronSource/IronSource.h>
#define BB_LEVELPLAY 1
#endif

extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);
extern "C" UIViewController* UnityGetGLViewController();
static void BBAdSend(NSString* what) { dispatch_async(dispatch_get_main_queue(), ^{ UnitySendMessage("Board Battles", "OnAdEvent", what.UTF8String); }); }
static NSString* bbAdError = @"";

#if BB_LEVELPLAY
@interface BBInterDelegate : NSObject <LPMInterstitialAdDelegate> @end
@interface BBRewardDelegate : NSObject <LPMRewardedAdDelegate> @property (nonatomic) BOOL earned; @end

static LPMInterstitialAd* bbInter;
static LPMRewardedAd* bbReward;
static BBInterDelegate* bbInterDelegate;
static BBRewardDelegate* bbRewardDelegate;
static BOOL bbStarted, bbStarting;
static NSString *bbKey = @"", *bbInterId = @"", *bbRewardId = @"";

static void BBLoadInter() { if (bbStarted && bbInter && !bbInter.isAdReady) [bbInter loadAd]; }
static void BBLoadReward() { if (bbStarted && bbReward && !bbReward.isAdReady) [bbReward loadAd]; }

@implementation BBInterDelegate
- (void)didLoadAdWithAdInfo:(LPMAdInfo*)adInfo { }
- (void)didFailToLoadAdWithAdUnitId:(NSString*)adUnitId error:(NSError*)error { bbAdError = [@"load " stringByAppendingString:error.localizedDescription ?: @""]; }
- (void)didDisplayAdWithAdInfo:(LPMAdInfo*)adInfo { }
- (void)didFailToDisplayAdWithAdInfo:(LPMAdInfo*)adInfo error:(NSError*)error { BBAdSend(@"inter_closed"); BBLoadInter(); }
- (void)didClickAdWithAdInfo:(LPMAdInfo*)adInfo { }
- (void)didCloseAdWithAdInfo:(LPMAdInfo*)adInfo { BBAdSend(@"inter_closed"); BBLoadInter(); }
@end

@implementation BBRewardDelegate
- (void)didLoadAdWithAdInfo:(LPMAdInfo*)adInfo { }
- (void)didFailToLoadAdWithAdUnitId:(NSString*)adUnitId error:(NSError*)error { bbAdError = [@"load " stringByAppendingString:error.localizedDescription ?: @""]; }
- (void)didDisplayAdWithAdInfo:(LPMAdInfo*)adInfo { self.earned = NO; }
- (void)didFailToDisplayAdWithAdInfo:(LPMAdInfo*)adInfo error:(NSError*)error { bbAdError = @"show"; BBAdSend(@"reward_unavailable"); BBLoadReward(); }
- (void)didClickAdWithAdInfo:(LPMAdInfo*)adInfo { }
- (void)didRewardAdWithAdInfo:(LPMAdInfo*)adInfo reward:(LPMReward*)reward { if (!self.earned) { self.earned = YES; BBAdSend(@"reward_earned"); } }
- (void)didCloseAdWithAdInfo:(LPMAdInfo*)adInfo { BBAdSend(@"reward_closed"); BBLoadReward(); }
@end

static void BBStart()
{
    if (bbStarted || bbStarting || bbKey.length == 0) return;
    bbStarting = YES;
    LPMInitRequest* req = [[[LPMInitRequestBuilder alloc] initWithAppKey:bbKey] build];
    [LevelPlay initWithRequest:req completion:^(LPMConfiguration* config, NSError* error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            bbStarting = NO;
            if (error) { bbAdError = [@"init " stringByAppendingString:error.localizedDescription ?: @""]; return; }
            bbStarted = YES; bbAdError = @"";
            if (!bbInter && bbInterId.length) { bbInter = [[LPMInterstitialAd alloc] initWithAdUnitId:bbInterId]; bbInterDelegate = [BBInterDelegate new]; [bbInter setDelegate:bbInterDelegate]; }
            if (!bbReward && bbRewardId.length) { bbReward = [[LPMRewardedAd alloc] initWithAdUnitId:bbRewardId]; bbRewardDelegate = [BBRewardDelegate new]; [bbReward setDelegate:bbRewardDelegate]; }
            BBLoadInter(); BBLoadReward();
        });
    }];
}
#endif

static NSString* BBAdStr(const char* s) { return s ? [NSString stringWithUTF8String:s] : @""; }

extern "C" {

bool BBAds_Init(const char* key, const char* interId, const char* rewardId)
{
#if BB_LEVELPLAY
    bbKey = BBAdStr(key); bbInterId = BBAdStr(interId); bbRewardId = BBAdStr(rewardId);
    if (bbRewardId.length == 0) bbRewardId = bbInterId;
    dispatch_async(dispatch_get_main_queue(), ^{ BBStart(); });
    return true;
#else
    bbAdError = @"no LevelPlay in this build";
    return false;
#endif
}

void BBAds_ShowInterstitial()
{
    dispatch_async(dispatch_get_main_queue(), ^{
#if BB_LEVELPLAY
        if (bbInter && bbInter.isAdReady) { [bbInter showAdWithViewController:UnityGetGLViewController() placementName:nil]; return; }
        BBLoadInter();
#endif
        BBAdSend(@"inter_closed");
    });
}

void BBAds_ShowRewarded()
{
    dispatch_async(dispatch_get_main_queue(), ^{
#if BB_LEVELPLAY
        // not loaded yet: start (again) and wait for it up to ten seconds
        __block int tries = 0;
        __block void (^attempt)(void);
        attempt = ^{
            if (bbReward && bbReward.isAdReady) { bbRewardDelegate.earned = NO; [bbReward showAdWithViewController:UnityGetGLViewController() placementName:nil]; attempt = nil; return; }
            if (tries++ == 0) { BBStart(); BBLoadReward(); }
            if (tries > 25) { BBAdSend(@"reward_unavailable"); attempt = nil; return; }
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(0.4 * NSEC_PER_SEC)), dispatch_get_main_queue(), attempt);
        };
        attempt();
#else
        BBAdSend(@"reward_unavailable");
#endif
    });
}

const char* BBAds_LastError()
{
    return strdup(bbAdError.UTF8String ?: "");
}

}

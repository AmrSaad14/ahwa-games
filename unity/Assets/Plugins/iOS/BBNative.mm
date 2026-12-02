// The iPhone's own pieces of Board Battles, called from C# (the BBiOS_* functions, Scripts/IOS.cs). Results go back
// with UnitySendMessage("Board Battles", …), the same messages the Android plugins send:
//   sign-in pages     ASWebAuthenticationSession (Google, Facebook): the page comes back with the app link
//                     ahwagames://auth?ticket=… → "OnAuthLink"
//   Sign in with Apple  the system sheet → "OnAppleSignIn" ("<identity token>|<first name>", or "error:<why>")
//   push              asks to show notifications, registers with Apple → "OnPushToken" ("apns:<hex>")
//   photo             the system photo picker, one picture, no access to the library; cut to a 320 x 320 JPEG
//                     (nothing of the original file comes along) → "OnPhotoPicked" (base64, "" cancelled, "error")
//   share             the share sheet with a message and a picture
//   voice chat        the audio session the way calling apps use it (Apple's echo canceller on)
//   tracking          the App Tracking Transparency question, before ads start → "OnTracking"
#import <UIKit/UIKit.h>
#import <AuthenticationServices/AuthenticationServices.h>
#import <UserNotifications/UserNotifications.h>
#import <PhotosUI/PhotosUI.h>
#import <AVFoundation/AVFoundation.h>
#import <AppTrackingTransparency/AppTrackingTransparency.h>
#import "UnityAppController.h"

extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);

static void BBSend(const char* method, NSString* value)
{
    NSString* v = value ?: @"";
    dispatch_async(dispatch_get_main_queue(), ^{ UnitySendMessage("Board Battles", method, v.UTF8String); });
}
static NSString* BBStr(const char* s) { return s ? [NSString stringWithUTF8String:s] : @""; }
static UIWindow* BBWindow()
{
    UIViewController* vc = UnityGetGLViewController();
    if (vc.view.window) return vc.view.window;
    for (UIScene* s in UIApplication.sharedApplication.connectedScenes)
        if ([s isKindOfClass:UIWindowScene.class]) for (UIWindow* w in ((UIWindowScene*)s).windows) if (w.isKeyWindow) return w;
    return nil;
}

/* ---------- sign-in pages and Sign in with Apple ---------- */

@interface BBAuth : NSObject <ASWebAuthenticationPresentationContextProviding, ASAuthorizationControllerDelegate, ASAuthorizationControllerPresentationContextProviding>
@property (nonatomic, strong) ASWebAuthenticationSession* session;
@property (nonatomic, strong) ASAuthorizationController* apple;
@end

@implementation BBAuth
+ (instancetype)shared { static BBAuth* a; static dispatch_once_t once; dispatch_once(&once, ^{ a = [BBAuth new]; }); return a; }
- (ASPresentationAnchor)presentationAnchorForWebAuthenticationSession:(ASWebAuthenticationSession*)session { return BBWindow(); }
- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController*)controller { return BBWindow(); }

- (void)open:(NSString*)url scheme:(NSString*)scheme
{
    NSURL* u = [NSURL URLWithString:url];
    if (!u) { BBSend("OnAuthLink", @""); return; }
    self.session = [[ASWebAuthenticationSession alloc] initWithURL:u callbackURLScheme:scheme completionHandler:^(NSURL* back, NSError* error) {
        BBSend("OnAuthLink", back ? back.absoluteString : @"");
        self.session = nil;
    }];
    self.session.presentationContextProvider = self;
    self.session.prefersEphemeralWebBrowserSession = NO;   // a Google account already signed in on the phone is offered
    if (![self.session start]) BBSend("OnAuthLink", @"");
}

- (void)appleSignIn
{
    ASAuthorizationAppleIDRequest* r = [[ASAuthorizationAppleIDProvider new] createRequest];
    r.requestedScopes = @[ASAuthorizationScopeFullName, ASAuthorizationScopeEmail];
    self.apple = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[r]];
    self.apple.delegate = self;
    self.apple.presentationContextProvider = self;
    [self.apple performRequests];
}
- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithAuthorization:(ASAuthorization*)authorization
{
    ASAuthorizationAppleIDCredential* c = (ASAuthorizationAppleIDCredential*)authorization.credential;
    if (![c isKindOfClass:ASAuthorizationAppleIDCredential.class] || !c.identityToken) { BBSend("OnAppleSignIn", @"error:no_token"); return; }
    NSString* token = [[NSString alloc] initWithData:c.identityToken encoding:NSUTF8StringEncoding];
    NSString* name = [(c.fullName.givenName ?: @"") stringByReplacingOccurrencesOfString:@"|" withString:@" "];
    BBSend("OnAppleSignIn", [NSString stringWithFormat:@"%@|%@", token, name]);
}
- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithError:(NSError*)error
{
    BBSend("OnAppleSignIn", error.code == ASAuthorizationErrorCanceled ? @"error:cancelled" : @"error:failed");
}
@end

/* ---------- push: the device token arrives in the app delegate ---------- */

@interface BBAppController : UnityAppController
@end
@implementation BBAppController
- (void)application:(UIApplication*)application didRegisterForRemoteNotificationsWithDeviceToken:(NSData*)deviceToken
{
    const unsigned char* b = (const unsigned char*)deviceToken.bytes;
    NSMutableString* hex = [NSMutableString stringWithCapacity:deviceToken.length * 2];
    for (NSUInteger i = 0; i < deviceToken.length; i++) [hex appendFormat:@"%02x", b[i]];
    BBSend("OnPushToken", [@"apns:" stringByAppendingString:hex]);
}
- (void)application:(UIApplication*)application didFailToRegisterForRemoteNotificationsWithError:(NSError*)error
{
    BBSend("OnPushError", error.localizedDescription);
}
@end
IMPL_APP_CONTROLLER_SUBCLASS(BBAppController)

/* ---------- the photo picker ---------- */

@interface BBPhoto : NSObject <PHPickerViewControllerDelegate>
@end
@implementation BBPhoto
+ (instancetype)shared { static BBPhoto* p; static dispatch_once_t once; dispatch_once(&once, ^{ p = [BBPhoto new]; }); return p; }
- (void)pick
{
    PHPickerConfiguration* c = [PHPickerConfiguration new];
    c.filter = PHPickerFilter.imagesFilter;
    c.selectionLimit = 1;
    PHPickerViewController* vc = [[PHPickerViewController alloc] initWithConfiguration:c];
    vc.delegate = self;
    [UnityGetGLViewController() presentViewController:vc animated:YES completion:nil];
}
- (void)picker:(PHPickerViewController*)picker didFinishPicking:(NSArray<PHPickerResult*>*)results
{
    [picker dismissViewControllerAnimated:YES completion:nil];
    NSItemProvider* item = results.firstObject.itemProvider;
    if (!item || ![item canLoadObjectOfClass:UIImage.class]) { BBSend("OnPhotoPicked", results.count ? @"error" : @""); return; }
    [item loadObjectOfClass:UIImage.class completionHandler:^(id<NSItemProviderReading> obj, NSError* error) {
        UIImage* img = [obj isKindOfClass:UIImage.class] ? (UIImage*)obj : nil;
        if (!img) { BBSend("OnPhotoPicked", @"error"); return; }
        // the middle square, upright, 320 x 320, drawn again (nothing of the original file comes along)
        const CGFloat size = 320;
        CGSize s = img.size; CGFloat side = MIN(s.width, s.height), k = size / side;
        UIGraphicsImageRendererFormat* f = [UIGraphicsImageRendererFormat defaultFormat]; f.scale = 1; f.opaque = YES;
        UIGraphicsImageRenderer* r = [[UIGraphicsImageRenderer alloc] initWithSize:CGSizeMake(size, size) format:f];
        UIImage* sq = [r imageWithActions:^(UIGraphicsImageRendererContext* ctx) {
            [img drawInRect:CGRectMake(-(s.width - side) / 2 * k, -(s.height - side) / 2 * k, s.width * k, s.height * k)];
        }];
        NSData* jpg = nil;
        for (CGFloat q = 0.85; q >= 0.5; q -= 0.1) { jpg = UIImageJPEGRepresentation(sq, q); if (jpg.length <= 30000) break; }
        BBSend("OnPhotoPicked", jpg ? [jpg base64EncodedStringWithOptions:0] : @"error");
    }];
}
@end

extern "C" {

void BBiOS_OpenAuth(const char* url, const char* scheme)
{
    NSString *u = BBStr(url), *s = BBStr(scheme);
    dispatch_async(dispatch_get_main_queue(), ^{ [[BBAuth shared] open:u scheme:s]; });
}

void BBiOS_AppleSignIn()
{
    dispatch_async(dispatch_get_main_queue(), ^{ [[BBAuth shared] appleSignIn]; });
}

void BBiOS_PushRegister()
{
    [[UNUserNotificationCenter currentNotificationCenter] requestAuthorizationWithOptions:(UNAuthorizationOptionAlert | UNAuthorizationOptionSound | UNAuthorizationOptionBadge)
        completionHandler:^(BOOL granted, NSError* error) {
            if (!granted) { BBSend("OnPushError", @"not allowed"); return; }
            dispatch_async(dispatch_get_main_queue(), ^{ [UIApplication.sharedApplication registerForRemoteNotifications]; });
        }];
}

void BBiOS_PickPhoto()
{
    dispatch_async(dispatch_get_main_queue(), ^{ [[BBPhoto shared] pick]; });
}

void BBiOS_Share(const char* text, const char* imagePath)
{
    NSString *t = BBStr(text), *p = BBStr(imagePath);
    dispatch_async(dispatch_get_main_queue(), ^{
        NSMutableArray* items = [NSMutableArray arrayWithObject:t];
        UIImage* img = p.length ? [UIImage imageWithContentsOfFile:p] : nil;
        if (img) [items addObject:img];
        UIActivityViewController* vc = [[UIActivityViewController alloc] initWithActivityItems:items applicationActivities:nil];
        UIViewController* root = UnityGetGLViewController();
        vc.popoverPresentationController.sourceView = root.view;
        vc.popoverPresentationController.sourceRect = CGRectMake(root.view.bounds.size.width / 2, root.view.bounds.size.height / 2, 1, 1);
        [root presentViewController:vc animated:YES completion:nil];
    });
}

/// Voice chat on: the audio session calling apps use (Apple's echo canceller removes the game's own sound from the
/// microphone). Off: back to game audio.
void BBiOS_VoiceChat(bool on)
{
    AVAudioSession* s = [AVAudioSession sharedInstance];
    NSError* e = nil;
    if (on) [s setCategory:AVAudioSessionCategoryPlayAndRecord mode:AVAudioSessionModeVoiceChat
                   options:(AVAudioSessionCategoryOptionDefaultToSpeaker | AVAudioSessionCategoryOptionAllowBluetooth) error:&e];
    else [s setCategory:AVAudioSessionCategorySoloAmbient mode:AVAudioSessionModeDefault options:0 error:&e];
    [s setActive:YES error:&e];
}

/// The microphone: 1 allowed, 0 refused, -1 not asked yet. Ask with BBiOS_AskMic (the answer comes back as "OnMic").
int BBiOS_MicState()
{
    switch ([AVAudioSession sharedInstance].recordPermission) {
        case AVAudioSessionRecordPermissionGranted: return 1;
        case AVAudioSessionRecordPermissionDenied: return 0;
        default: return -1;
    }
}
void BBiOS_AskMic()
{
    [[AVAudioSession sharedInstance] requestRecordPermission:^(BOOL granted) { BBSend("OnMic", granted ? @"1" : @"0"); }];
}

/// App Tracking Transparency: asked once, before ads start ("OnTracking": authorized, denied, restricted).
void BBiOS_AskTracking()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        [ATTrackingManager requestTrackingAuthorizationWithCompletionHandler:^(ATTrackingManagerAuthorizationStatus st) {
            BBSend("OnTracking", st == ATTrackingManagerAuthorizationStatusAuthorized ? @"authorized" : st == ATTrackingManagerAuthorizationStatusDenied ? @"denied" : st == ATTrackingManagerAuthorizationStatusRestricted ? @"restricted" : @"unknown");
        }];
    });
}
int BBiOS_TrackingState() { return (int)ATTrackingManager.trackingAuthorizationStatus; }   // 0 not asked yet

}

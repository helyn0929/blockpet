// 用 Google 登入（iOS，2026-12-10）：Google 官方 GoogleSignIn-iOS SDK（Swift Package，見 Assets/Editor/Auth/GoogleSignInDependencies.xml）。
// 不用舊的 google-signin-unity 套件（只支援 GoogleSignIn 5.x，跟 Firebase 12 衝突，已停用）。
// C# 端：Assets/Scripts/FirebaseManager.GoogleSignIn.cs。
//
// 流程：C# 呼叫 _BlockPet_GoogleSignIn → 跳出 Google 帳號選擇（ASWebAuthenticationSession）→
//       回傳 ID token＋access token（＋Email）給 C#，C# 用 GoogleAuthProvider 換成 Firebase 憑證登入。
// Client ID 讀 App 裡的 GoogleService-Info.plist（CLIENT_ID）；網址 scheme（REVERSED_CLIENT_ID）由 Assets/Editor/iOSGoogleSignInPostBuild.cs 加進 Info.plist。
#import <UIKit/UIKit.h>
#import <GoogleSignIn/GoogleSignIn.h>
#include "AppDelegateListener.h"

extern UIViewController* UnityGetGLViewController();

// status：0 成功、1 玩家取消、2 失敗。字串在回呼結束後就釋放，C# 要當場複製。
typedef void (*BlockPetGoogleSignInCallback)(int status, const char* idToken, const char* accessToken, const char* email, const char* error);

// ─── 登入網址回呼 ──────────────────────────────────────────────────────
// iOS 13 以上 Google 用 ASWebAuthenticationSession 自己收回呼，這裡是保險：網址從 BlockPetSceneDelegate 轉給
// UnityAppController 的 application:openURL:options:，Unity 再發 kUnityOnOpenURL 通知給所有 AppDelegateListener。
@interface BlockPetGoogleSignInListener : NSObject <AppDelegateListener>
@end

@implementation BlockPetGoogleSignInListener

static BlockPetGoogleSignInListener* s_listener;

+ (void)load
{
    s_listener = [BlockPetGoogleSignInListener new];
    UnityRegisterAppDelegateListener(s_listener);
}

- (void)onOpenURL:(NSNotification*)notification
{
    NSURL* url = notification.userInfo[@"url"];
    if ([url isKindOfClass: [NSURL class]]) [GIDSignIn.sharedInstance handleURL: url];
}

@end

// ─── 給 C# 呼叫 ────────────────────────────────────────────────────────

static NSString* ClientIdFromPlist()
{
    NSString* path = [[NSBundle mainBundle] pathForResource: @"GoogleService-Info" ofType: @"plist"];
    if (path == nil) return nil;
    NSDictionary* dict = [NSDictionary dictionaryWithContentsOfFile: path];
    id cid = dict[@"CLIENT_ID"];
    return [cid isKindOfClass: [NSString class]] && [cid length] > 0 ? cid : nil;
}

// 目前最上層的畫面（有別的畫面蓋在 Unity 上時，要從最上面那個跳出 Google 的登入頁）
static UIViewController* TopViewController()
{
    UIViewController* vc = UnityGetGLViewController();
    while (vc.presentedViewController != nil && !vc.presentedViewController.isBeingDismissed) vc = vc.presentedViewController;
    return vc;
}

extern "C" bool _BlockPet_GoogleSignInConfigured()
{
    return ClientIdFromPlist() != nil;
}

extern "C" void _BlockPet_GoogleSignIn(BlockPetGoogleSignInCallback callback)
{
    if (callback == NULL) return;
    dispatch_async(dispatch_get_main_queue(), ^{
        NSString* clientId = ClientIdFromPlist();
        if (clientId == nil)
        {
            callback(2, NULL, NULL, NULL, "GoogleService-Info.plist 沒有 CLIENT_ID");
            return;
        }
        UIViewController* presenter = TopViewController();
        if (presenter == nil)
        {
            callback(2, NULL, NULL, NULL, "找不到可以顯示登入頁的畫面");
            return;
        }
        GIDSignIn.sharedInstance.configuration = [[GIDConfiguration alloc] initWithClientID: clientId];
        [GIDSignIn.sharedInstance signInWithPresentingViewController: presenter
                                                           completion: ^(GIDSignInResult* result, NSError* error) {
            if (error != nil)
            {
                bool canceled = [error.domain isEqualToString: kGIDSignInErrorDomain] && error.code == kGIDSignInErrorCodeCanceled;
                callback(canceled ? 1 : 2, NULL, NULL, NULL, error.localizedDescription.UTF8String);
                return;
            }
            GIDGoogleUser* user = result.user;
            NSString* idToken = user.idToken.tokenString;
            NSString* accessToken = user.accessToken.tokenString;
            if (idToken.length == 0)
            {
                callback(2, NULL, NULL, NULL, "Google 沒有給 ID token");
                return;
            }
            callback(0, idToken.UTF8String, accessToken.UTF8String, user.profile.email.UTF8String, NULL);
        }];
    });
}

// 登出 Firebase 時一起登出 Google，下次登入才會再讓玩家選帳號
extern "C" void _BlockPet_GoogleSignOut()
{
    dispatch_async(dispatch_get_main_queue(), ^{ [GIDSignIn.sharedInstance signOut]; });
}

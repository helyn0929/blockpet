// 2026-12-07：用 Xcode 27（iOS 27 SDK）編譯的 App 一定要用 UIScene 生命週期，不然一啟動就被系統擋下
// （「UIScene life cycle is required for apps built with this SDK」）。Unity 2022.3 的 iOS 專案還是舊的 AppDelegate 寫法，
// 這裡補一個場景代理，把場景事件轉給 UnityAppController 原本的 application* 方法。
// Info.plist 的 UIApplicationSceneManifest 和「等場景接上才初始化 Unity」由 Assets/Editor/iOSScenePostBuild.cs 加上。
#import <UIKit/UIKit.h>
#include "UnityAppController.h"

@interface BlockPetSceneDelegate : UIResponder <UIWindowSceneDelegate>
@end

@implementation BlockPetSceneDelegate

static id<UIApplicationDelegate> AppDelegate() { return UIApplication.sharedApplication.delegate; }

- (UIWindow*)window { return GetAppController().window; }
- (void)setWindow:(UIWindow*)window {} // 視窗由 Unity 自己建立（initUnityWithApplication 裡用目前的場景）

static void ForwardURLContexts(NSSet<UIOpenURLContext*>* contexts)
{
    id<UIApplicationDelegate> d = AppDelegate();
    if (![d respondsToSelector: @selector(application:openURL:options:)]) return;
    for (UIOpenURLContext* ctx in contexts)
    {
        NSMutableDictionary* opts = [NSMutableDictionary dictionary];
        if (ctx.options.sourceApplication) opts[UIApplicationOpenURLOptionsSourceApplicationKey] = ctx.options.sourceApplication;
        if (ctx.options.annotation) opts[UIApplicationOpenURLOptionsAnnotationKey] = ctx.options.annotation;
        [d application: UIApplication.sharedApplication openURL: ctx.URL options: opts];
    }
}

static void ForwardActivity(NSUserActivity* activity)
{
    id<UIApplicationDelegate> d = AppDelegate();
    if ([d respondsToSelector: @selector(application:continueUserActivity:restorationHandler:)])
        [d application: UIApplication.sharedApplication continueUserActivity: activity restorationHandler: ^(NSArray* objs) {}];
}

- (void)scene:(UIScene*)scene willConnectToSession:(UISceneSession*)session options:(UISceneConnectionOptions*)connectionOptions
{
    // 冷啟動時帶進來的網址／活動：舊寫法是在 didFinishLaunching 的 launchOptions 裡，這裡補轉一次
    if (connectionOptions.URLContexts.count > 0) ForwardURLContexts(connectionOptions.URLContexts);
    for (NSUserActivity* a in connectionOptions.userActivities) ForwardActivity(a);
}

- (void)sceneDidBecomeActive:(UIScene*)scene
{
    // Unity 還沒初始化的話，applicationDidBecomeActive 會呼叫 initUnityWithApplication（這時場景已是前景作用中，視窗掛得上去）
    [GetAppController() applicationDidBecomeActive: UIApplication.sharedApplication];
}

- (void)sceneWillResignActive:(UIScene*)scene
{
    [GetAppController() applicationWillResignActive: UIApplication.sharedApplication];
}

- (void)sceneWillEnterForeground:(UIScene*)scene
{
    [GetAppController() applicationWillEnterForeground: UIApplication.sharedApplication];
}

- (void)sceneDidEnterBackground:(UIScene*)scene
{
    [GetAppController() applicationDidEnterBackground: UIApplication.sharedApplication];
}

- (void)scene:(UIScene*)scene openURLContexts:(NSSet<UIOpenURLContext*>*)URLContexts
{
    ForwardURLContexts(URLContexts);
}

- (void)scene:(UIScene*)scene continueUserActivity:(NSUserActivity*)userActivity
{
    ForwardActivity(userActivity);
}

@end

// 用 Apple 登入 → Firebase（iOS，2026-12-10）：直接用 Firebase iOS SDK 的 Apple 專用憑證登入。
//
// 為什麼不用 C# 的 OAuthProvider.GetCredential("apple.com", idToken, rawNonce, null)：
// Firebase C++ SDK（Unity 版底下就是它）把 null 的 access token 傳成 nil，Firebase iOS SDK 11 起改成 Swift、這個參數不能是 nil，
// 被轉成空字串送出 access_token=，Firebase 伺服器就回「Invalid OAuth response from apple.com」
// （firebase/firebase-cpp-sdk#1954，2026-12-10 還沒修；玩家在 Xcode 看到的就是這個錯誤）。
// 這裡改用 Apple 專用的 appleCredentialWithIDToken:rawNonce:fullName:（不帶 access token）。
//
// Unity 的 Firebase 包的是同一個 iOS 的 FIRAuth，這裡登入後 C# 的 FirebaseAuth.CurrentUser、StateChanged 也會跟著更新。
// 用執行期找類別（NSClassFromString）呼叫，不 import FirebaseAuth（它是 Swift 套件，從 Unity 的 .mm 引用要另外開模組設定）。
// C# 端：FirebaseManager.cs 的 SignInWithApple、LinkWithApple。
#import <Foundation/Foundation.h>
#import <objc/message.h>

// ok：1 成功；uid：成功時的使用者；error：失敗原因；code：Firebase 錯誤碼（FIRAuthErrorCode，例如 17007 這個 Email 已經用別的方式註冊）
typedef void (*BlockPetAppleFirebaseCallback)(int ok, const char* uid, const char* error, int code);

static void Fail(BlockPetAppleFirebaseCallback cb, NSString* msg, NSInteger code)
{
    cb(0, NULL, msg.UTF8String, (int)code);
}

// link：0＝登入；1＝把 Apple 綁到目前登入的帳號
extern "C" void _BlockPet_FirebaseAppleCredential(const char* idTokenC, const char* rawNonceC, int link, BlockPetAppleFirebaseCallback cb)
{
    if (cb == NULL) return;
    NSString* idToken = idTokenC ? [NSString stringWithUTF8String: idTokenC] : nil;
    NSString* rawNonce = rawNonceC ? [NSString stringWithUTF8String: rawNonceC] : nil;
    dispatch_async(dispatch_get_main_queue(), ^{
        if (idToken.length == 0 || rawNonce.length == 0) { Fail(cb, @"缺少 Apple ID token 或 nonce", -1); return; }

        Class providerClass = NSClassFromString(@"FIROAuthProvider");
        SEL makeCred = NSSelectorFromString(@"appleCredentialWithIDToken:rawNonce:fullName:");
        if (providerClass == Nil || ![providerClass respondsToSelector: makeCred]) { Fail(cb, @"找不到 FIROAuthProvider appleCredentialWithIDToken（Firebase iOS SDK 太舊？）", -2); return; }
        id credential = ((id (*)(id, SEL, NSString*, NSString*, id))objc_msgSend)(providerClass, makeCred, idToken, rawNonce, nil);
        if (credential == nil) { Fail(cb, @"建立 Apple 憑證失敗", -3); return; }

        Class authClass = NSClassFromString(@"FIRAuth");
        if (authClass == Nil || ![authClass respondsToSelector: @selector(auth)]) { Fail(cb, @"找不到 FIRAuth", -4); return; }
        id auth = ((id (*)(id, SEL))objc_msgSend)(authClass, @selector(auth));
        if (auth == nil) { Fail(cb, @"Firebase 還沒初始化", -5); return; }

        void (^done)(id, NSError*) = ^(id result, NSError* error) {
            if (error != nil) { Fail(cb, error.localizedDescription ?: @"Firebase 登入失敗", error.code); return; }
            NSString* uid = nil;
            // Unity 產生的 Xcode 專案關掉了 Objective-C 例外，不能用 @try；先確認有 user、uid 再讀
            id user = [result respondsToSelector: NSSelectorFromString(@"user")] ? ((id (*)(id, SEL))objc_msgSend)(result, NSSelectorFromString(@"user")) : nil;
            id u = [user respondsToSelector: NSSelectorFromString(@"uid")] ? ((id (*)(id, SEL))objc_msgSend)(user, NSSelectorFromString(@"uid")) : nil;
            if ([u isKindOfClass: [NSString class]]) uid = u;
            cb(1, uid.UTF8String, NULL, 0);
        };

        if (link)
        {
            id user = [auth valueForKey: @"currentUser"];
            SEL linkSel = NSSelectorFromString(@"linkWithCredential:completion:");
            if (user == nil || ![user respondsToSelector: linkSel]) { Fail(cb, @"沒有登入中的帳號可以綁定", -6); return; }
            ((void (*)(id, SEL, id, id))objc_msgSend)(user, linkSel, credential, done);
        }
        else
        {
            SEL signInSel = NSSelectorFromString(@"signInWithCredential:completion:");
            if (![auth respondsToSelector: signInSel]) { Fail(cb, @"找不到 signInWithCredential", -7); return; }
            ((void (*)(id, SEL, id, id))objc_msgSend)(auth, signInSel, credential, done);
        }
    });
}

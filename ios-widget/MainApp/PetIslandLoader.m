// App 啟動時把動態島的 Swift 橋接（PetIslandApp.swift 的 BlockPetIslandBridge）裝上去，
// 讓 Unity 發的 BlockPetIslandUpdate／BlockPetIslandEnd 通知有人接。不用改 Unity 產生的 UnityAppController。
#import <Foundation/Foundation.h>

__attribute__((constructor)) static void BlockPetIslandLoad(void)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        Class bridge = NSClassFromString(@"BlockPetIslandBridge");
        SEL install = NSSelectorFromString(@"install");
        if (bridge != nil && [bridge respondsToSelector:install])
        {
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Warc-performSelector-leaks"
            [bridge performSelector:install];
#pragma clang diagnostic pop
        }
    });
}

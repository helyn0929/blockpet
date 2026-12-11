// 動態島（即時動態，設計文件 5.30）：Unity 叫這裡，這裡發通知給主 App 的 Swift（ios-widget/BlockPetWidget/MainApp/PetIslandApp.swift），
// 由它用 ActivityKit 開始／更新／結束。用通知是因為 ActivityKit 的型別和「點寵物」的 App Intent 要編在主 App target，
// UnityFramework 直接呼叫會連結不到。C# 端：Assets/Scripts/Widget/PetIslandSync.cs
#import <Foundation/Foundation.h>

static NSString* BlockPetIslandStr(const char* s) { return s ? [NSString stringWithUTF8String: s] : @""; }

extern "C" void _BlockPet_IslandUpdate(const char* room, const char* petName, const char* line, const char* petFile)
{
    NSDictionary* info = @{
        @"room": BlockPetIslandStr(room),
        @"petName": BlockPetIslandStr(petName),
        @"line": BlockPetIslandStr(line),
        @"pet": BlockPetIslandStr(petFile),
    };
    dispatch_async(dispatch_get_main_queue(), ^{
        [[NSNotificationCenter defaultCenter] postNotificationName: @"BlockPetIslandUpdate" object: nil userInfo: info];
    });
}

extern "C" void _BlockPet_IslandEnd()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        [[NSNotificationCenter defaultCenter] postNotificationName: @"BlockPetIslandEnd" object: nil userInfo: nil];
    });
}

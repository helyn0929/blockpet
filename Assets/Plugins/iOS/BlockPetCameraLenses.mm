// 相機鏡頭清單（設計文件 5.27 的 2026-12-11 改版）：用 AVFoundation 查後鏡頭的超廣角／廣角／長焦、前鏡頭，
// 和多鏡頭虛擬裝置的切換點（算長焦倍率用）、機型代號（查不到切換點時對機型表）。
// 回傳格式由 C# 的 CameraLensRules.ParseNative 解析：一行一筆、tab 分隔。C# 端：Assets/Scripts/CameraLenses.cs
#import <AVFoundation/AVFoundation.h>
#import <sys/utsname.h>
#include <string.h>
#include <stdlib.h>

static char* BlockPetCopyString(NSString* s)
{
    const char* c = [s UTF8String];
    if (c == NULL) c = "";
    char* r = (char*)malloc(strlen(c) + 1); // IL2CPP 收到後會 free
    strcpy(r, c);
    return r;
}

static AVCaptureDevice* BlockPetFirst(NSArray<AVCaptureDeviceType>* types, AVCaptureDevicePosition pos)
{
    AVCaptureDeviceDiscoverySession* ds = [AVCaptureDeviceDiscoverySession
        discoverySessionWithDeviceTypes:types mediaType:AVMediaTypeVideo position:pos];
    return ds.devices.count > 0 ? ds.devices.firstObject : nil;
}

static NSString* BlockPetClean(NSString* s)
{
    return [[s stringByReplacingOccurrencesOfString:@"\t" withString:@" "]
               stringByReplacingOccurrencesOfString:@"\n" withString:@" "];
}

extern "C" char* _BlockPet_CameraLenses()
{
    NSMutableString* out = [NSMutableString string];
    // 專案關掉了 Objective-C 例外（不能用 @try）；這些 API 不會丟例外
    AVCaptureDevice* u = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInUltraWideCamera], AVCaptureDevicePositionBack);
    AVCaptureDevice* w = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInWideAngleCamera], AVCaptureDevicePositionBack);
    AVCaptureDevice* t = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInTelephotoCamera], AVCaptureDevicePositionBack);
    AVCaptureDevice* f = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInWideAngleCamera], AVCaptureDevicePositionFront);
    if (u) [out appendFormat:@"u\t%@\n", BlockPetClean(u.localizedName)];
    if (w) [out appendFormat:@"w\t%@\n", BlockPetClean(w.localizedName)];
    if (t) [out appendFormat:@"t\t%@\n", BlockPetClean(t.localizedName)];
    if (f) [out appendFormat:@"f\t%@\n", BlockPetClean(f.localizedName)];

    // 長焦倍率：有長焦才查。三鏡頭優先，再來廣角＋長焦雙鏡頭（切換點以虛擬裝置最廣的那顆為 1）
    if (t)
    {
        AVCaptureDevice* v = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInTripleCamera], AVCaptureDevicePositionBack);
        BOOL hasUltra = v != nil;
        if (!v) v = BlockPetFirst(@[AVCaptureDeviceTypeBuiltInDualCamera], AVCaptureDevicePositionBack);
        if (v)
        {
            NSArray<NSNumber*>* factors = v.virtualDeviceSwitchOverVideoZoomFactors;
            NSMutableArray<NSString*>* parts = [NSMutableArray array];
            for (NSNumber* n in factors) [parts addObject:[NSString stringWithFormat:@"%.4f", n.doubleValue]];
            if (parts.count > 0)
                [out appendFormat:@"v\t%@\t%@\n", hasUltra ? @"1" : @"0", [parts componentsJoinedByString:@","]];
        }
    }

    struct utsname sys;
    if (uname(&sys) == 0) [out appendFormat:@"m\t%s\n", sys.machine];
    return BlockPetCopyString(out);
}

// 相機權限（點小工具進相機時用，設計文件 5.30 ⑥）：0＝還沒問、1＝家長控制擋住、2＝拒絕、3＝允許
extern "C" int _BlockPet_CameraAuthStatus()
{
    return (int)[AVCaptureDevice authorizationStatusForMediaType: AVMediaTypeVideo];
}

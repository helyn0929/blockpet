import Foundation
import ActivityKit
import AppIntents

// 動態島（即時動態，設計文件 5.30）：小工具和 App 兩邊都要編譯這個檔案（iOSWidgetPostBuild 加進兩個 target）。
// App 開始／更新／結束即時動態（ios-widget/MainApp/PetIslandApp.swift）；小工具畫動態島和鎖定畫面（PetIsland.swift）。

@available(iOS 16.1, *)
struct PetIslandAttributes: ActivityAttributes {
    public struct ContentState: Codable, Hashable {
        /// 寵物名字（鎖定畫面小字）
        var petName: String
        /// 一句台詞（鎖定畫面大字；Unity IslandLines 選好的）
        var line: String
        /// 寵物圖：App Group widget/art/ 裡的檔名（WidgetSync 寫的）；空字串＝用小工具內建的圖
        var pet: String
        /// 營地 id（點了進這個營地的相機）
        var room: String
        /// 剛被摸（iOS 17）：這個時間以前是跳起來的樣子
        var hopUntil: Date?
    }
}

/// iOS 17 以上：點動態島展開畫面的寵物 → 跳一下冒愛心約 3 秒，不打開 App。
/// LiveActivityIntent 是在 App 的程序裡執行（系統會在背景叫醒 App），所以兩個 target 都要有。
@available(iOS 17.0, *)
struct PetIslandTapIntent: LiveActivityIntent {
    static var title: LocalizedStringResource = "摸摸寵物"
    static var isDiscoverable = false

    init() {}

    func perform() async throws -> some IntentResult {
        let seconds: TimeInterval = 3
        let live = Activity<PetIslandAttributes>.activities.filter { $0.activityState == .active }
        for a in live {
            var s = a.content.state
            s.hopUntil = Date().addingTimeInterval(seconds)
            await a.update(ActivityContent(state: s, staleDate: nil))
        }
        try? await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
        for a in live {
            var s = a.content.state
            s.hopUntil = nil
            await a.update(ActivityContent(state: s, staleDate: nil))
        }
        return .result()
    }
}

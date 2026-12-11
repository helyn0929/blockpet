import Foundation
import ActivityKit

// App 這邊的動態島（設計文件 5.30）：Unity 的 BlockPetIsland.mm 發通知 → 這裡開始、更新或結束即時動態。
// 一次只有一個；關掉設定裡的開關＝馬上結束。PetIslandLoader.m 在 App 啟動時呼叫 install。

@objc(BlockPetIslandBridge)
public class BlockPetIslandBridge: NSObject {
    private static var installed = false

    @objc public static func install() {
        guard !installed else { return }
        installed = true
        let center = NotificationCenter.default
        center.addObserver(forName: Notification.Name("BlockPetIslandUpdate"), object: nil, queue: .main) { note in
            guard #available(iOS 16.1, *) else { return }
            let info = note.userInfo ?? [:]
            func text(_ key: String) -> String { info[key] as? String ?? "" }
            let state = PetIslandAttributes.ContentState(petName: text("petName"), line: text("line"),
                                                         pet: text("pet"), room: text("room"), hopUntil: nil)
            Task { await PetIslandRunner.show(state) }
        }
        center.addObserver(forName: Notification.Name("BlockPetIslandEnd"), object: nil, queue: .main) { _ in
            guard #available(iOS 16.1, *) else { return }
            Task { await PetIslandRunner.endAll() }
        }
    }
}

@available(iOS 16.1, *)
enum PetIslandRunner {
    typealias State = PetIslandAttributes.ContentState

    static func show(_ state: State) async {
        guard ActivityAuthorizationInfo().areActivitiesEnabled else {
            NSLog("[PetIsland] 即時動態被關掉了（系統設定）")
            return
        }
        let live = Activity<PetIslandAttributes>.activities.filter { $0.activityState == .active }
        if let a = live.first {
            for extra in live.dropFirst() { await end(extra) } // 一次只有一個
            if #available(iOS 16.2, *) {
                await a.update(ActivityContent(state: state, staleDate: nil))
            } else {
                await a.update(using: state)
            }
            return
        }
        do {
            if #available(iOS 16.2, *) {
                _ = try Activity.request(attributes: PetIslandAttributes(), content: ActivityContent(state: state, staleDate: nil), pushType: nil)
            } else {
                _ = try Activity.request(attributes: PetIslandAttributes(), contentState: state, pushType: nil)
            }
        } catch {
            NSLog("[PetIsland] 開始失敗：\(error)")
        }
    }

    static func endAll() async {
        for a in Activity<PetIslandAttributes>.activities { await end(a) }
    }

    static func end(_ a: Activity<PetIslandAttributes>) async {
        if #available(iOS 16.2, *) {
            await a.end(nil, dismissalPolicy: .immediate)
        } else {
            await a.end(using: nil, dismissalPolicy: .immediate)
        }
    }
}

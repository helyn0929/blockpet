import WidgetKit
import SwiftUI
import ActivityKit
import UIKit

// 動態島和鎖定畫面的樣子（設計文件 5.30 ②；設計稿 IslandCompact、IslandMinimal、IslandExpanded、IslandLockA）。
// 寵物圖是靜態的；點了都打開 App 進最後進的營地的相機，只有 iOS 17 展開時點寵物是跳一下、不打開 App。

@available(iOSApplicationExtension 16.1, *)
struct PetIslandWidget: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: PetIslandAttributes.self) { context in
            IslandLockView(state: context.state)
                .activityBackgroundTint(Color.black.opacity(0.25))
                .activitySystemActionForegroundColor(.white)
                .widgetURL(cameraURL(context.state.room))
        } dynamicIsland: { context in
            let state = context.state
            return DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    IslandTappablePet(state: state, size: CGSize(width: 130, height: 112))
                }
                DynamicIslandExpandedRegion(.trailing) {
                    IslandCameraButton(room: state.room)
                }
            } compactLeading: {
                EmptyView() // 左邊留空
            } compactTrailing: {
                IslandPetImage(state: state, size: CGSize(width: 34, height: 30))
            } minimal: {
                IslandPetImage(state: state, size: CGSize(width: 22, height: 22)) // 整隻縮小、不裁切
            }
            .widgetURL(cameraURL(state.room))
        }
    }
}

/// 寵物圖：從 App Group 讀，縮到要的大小（即時動態的圖太大會畫不出來）
@available(iOSApplicationExtension 16.1, *)
struct IslandPetImage: View {
    let state: PetIslandAttributes.ContentState
    let size: CGSize
    var hopping = false

    var body: some View {
        IslandArt.pet(state.pet, size: size)
            .resizable()
            .scaledToFit()
            .frame(width: size.width, height: size.height)
            .hop(hopping)
    }
}

enum IslandArt {
    static func pet(_ file: String, size: CGSize) -> Image {
        guard !file.isEmpty, let dir = SharedIndex.dir,
              let ui = UIImage(contentsOfFile: dir.appendingPathComponent("art/" + file).path) else { return Image("Pet") }
        let scale: CGFloat = 3
        let fit = min(size.width * scale / max(ui.size.width, 1), size.height * scale / max(ui.size.height, 1), 1)
        let target = CGSize(width: max(1, ui.size.width * fit), height: max(1, ui.size.height * fit))
        return Image(uiImage: ui.preparingThumbnail(of: target) ?? ui)
    }
}

/// 展開畫面的寵物（130 × 112）：iOS 17 以上點了跳一下＋冒愛心，不打開 App
@available(iOSApplicationExtension 16.1, *)
struct IslandTappablePet: View {
    let state: PetIslandAttributes.ContentState
    let size: CGSize

    var body: some View {
        let hopping = (state.hopUntil ?? .distantPast) > Date()
        let pet = ZStack(alignment: .bottom) {
            IslandPetImage(state: state, size: size, hopping: hopping)
            if hopping { HopHearts(width: size.width) }
        }
        .frame(width: size.width, height: size.height)

        if #available(iOSApplicationExtension 17.0, *) {
            Button(intent: PetIslandTapIntent()) { pet.contentShape(Rectangle()) }
                .buttonStyle(.plain)
        } else {
            pet
        }
    }
}

/// 紅色圓形相機鈕（直徑 64、#E86B4F、白邊 3 #FFFCF4）＋「拍一張」14 Black
struct IslandCameraButton: View {
    let room: String

    var body: some View {
        let content = VStack(spacing: 6) {
            ZStack {
                Circle().fill(Color(hex: 0xE86B4F))
                Circle().stroke(Color(hex: 0xFFFCF4), lineWidth: 3)
                Image(systemName: "camera.fill")
                    .font(.system(size: 24, weight: .bold))
                    .foregroundColor(.white)
            }
            .frame(width: 64, height: 64)
            Text("拍一張")
                .font(.system(size: 14, weight: .black))
                .foregroundColor(.white)
        }
        .frame(maxHeight: .infinity)

        if let url = cameraURL(room) {
            Link(destination: url) { content }
        } else {
            content
        }
    }
}

/// 鎖定畫面（IslandLockA 毛玻璃極簡）：左邊寵物 76 × 70 站在草地上；右邊寵物名字（小）＋一句台詞（大）
@available(iOSApplicationExtension 16.1, *)
struct IslandLockView: View {
    let state: PetIslandAttributes.ContentState

    var body: some View {
        HStack(spacing: 14) {
            ZStack(alignment: .bottom) {
                Ellipse()
                    .fill(Color(red: 143 / 255, green: 168 / 255, blue: 104 / 255).opacity(0.55))
                    .frame(width: 70, height: 16)
                IslandPetImage(state: state, size: CGSize(width: 76, height: 70))
                    .padding(.bottom, 5)
            }
            .frame(width: 80, height: 76)

            VStack(alignment: .leading, spacing: 4) {
                Text(state.petName)
                    .font(.system(size: 12, weight: .bold, design: .rounded))
                    .foregroundColor(Color.white.opacity(0.7))
                    .lineLimit(1)
                    .minimumScaleFactor(0.6) // 名字太長自動縮小
                // 【未定】設計是 Huninn 20，先用系統圓體
                Text(state.line)
                    .font(.system(size: 20, weight: .heavy, design: .rounded))
                    .foregroundColor(.white)
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 8)
        .frame(height: 92)
        // 不自己畫毛玻璃：即時動態裡 Material 畫不出來，會變成黑底。
        // 半透明毛玻璃交給系統：上面 activityBackgroundTint 用有透明度的顏色，系統會幫鎖定畫面卡片做模糊；圓角也由系統給。
    }
}

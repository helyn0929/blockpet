import WidgetKit
import SwiftUI
import AppIntents

// BlockPet 手機桌面小工具（設計文件 5.22；設計稿 WidgetC、WidgetS）。
// 資料由 Unity App 寫進 App Group 共用資料夾的 widget/（Assets/Scripts/Widget/WidgetSync.cs）：
// rooms.json（我所有的營地）＋ art/（寵物每一種樣子、每個背景）＋ photos/（每個營地的最新照片）。
// 2026-12-08：iOS 17 以上長按「編輯小工具」可以選營地（預設最後進的營地）；寵物和背景用營地真的樣子。
// 長方形 systemMedium（WidgetC）＝營地底圖＋寵物＋左上愛心＋進化條＋右邊營地最新照片（拍立得）；沒有照片時寵物回到正中間。
// 正方形 systemSmall（WidgetS）＝滿版營地最新照片＋左下小小的寵物；沒有照片時改成營地底圖＋寵物置中。
// 尺寸以設計稿的 pt 為準：長方形 338 × 158、正方形 158 × 158；實際大小依機型不同，位置照比例換算。

// MARK: - 資料

/// App Group（跟 Unity 的 WidgetSync.AppGroupId、兩邊的 entitlements 一樣）
let appGroupId = "group.com.linnTech.blockpet"

struct PetEntry: TimelineEntry {
    let date: Date
    /// 愛心 0～5（半顆為單位）
    let hearts: Double
    /// 進化條各色張數，順序：美食、自然、城市、生活人物、寵物
    let evolution: [Double]
    /// 營地最新照片（nil＝營地還沒有照片）
    let photo: LatestPhoto?
    /// 這個營地主角的樣子（App 存的；nil＝用小工具內建的圖）
    var pet: Image? = nil
    /// 營地背景（App 存的；nil＝用小工具內建的圖）和它的高寬比
    var background: Image? = nil
    var backgroundAspect: CGFloat = 1364.0 / 690.0
    /// 素色底（新空間的蛋還沒開）
    var plain = false

    /// 小工具選單裡的預覽、App 還沒寫過資料時的示意（設計稿的示範照片）
    static let sample = PetEntry(date: Date(), hearts: 4, evolution: [28, 14, 8, 12, 6],
                                 photo: LatestPhoto(image: Image("LatestPhoto"), who: "小美", initial: "美", ago: "3 分鐘前", color: Color(hex: 0xE88AA8)))
}

/// 營地最新照片
struct LatestPhoto {
    let image: Image
    let who: String
    let initial: String
    let ago: String
    let color: Color
}

/// App 寫的 rooms.json 裡的一個營地（Unity WidgetSync.WidgetRoom；空字串＝沒有）
struct SharedRoom: Decodable {
    let id: String
    let name: String
    let pet: String
    let bg: String
    let hearts: Double
    let nextDropAt: Int64      // 下一次掉半顆的時間（毫秒）；0＝不知道
    let dropHours: Double
    let evolution: [Double]
    let photo: String
    let who: String
    let initial: String
    let color: String
    let takenAt: Int64
    let full: Bool
    let egg: Bool

    /// 某個時間點的愛心：過了下一次掉心的時間，每 dropHours 小時再掉半顆
    func hearts(at date: Date) -> Double {
        guard nextDropAt > 0 else { return hearts }
        let next = Date(timeIntervalSince1970: Double(nextDropAt) / 1000)
        guard date >= next else { return hearts }
        let steps = 1 + floor(date.timeIntervalSince(next) / (max(dropHours, 0.1) * 3600))
        return max(0, hearts - 0.5 * steps)
    }
}

/// App 寫的 rooms.json：我所有的營地，last＝最後進的營地
struct SharedIndex: Decodable {
    let last: String
    let rooms: [SharedRoom]

    static var dir: URL? {
        FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: appGroupId)?.appendingPathComponent("widget", isDirectory: true)
    }

    static func load() -> SharedIndex? {
        guard let dir = dir, let data = try? Data(contentsOf: dir.appendingPathComponent("rooms.json")) else { return nil }
        return try? JSONDecoder().decode(SharedIndex.self, from: data)
    }

    /// 選的營地；沒選、或已經離開那個營地：最後進的營地
    func room(_ id: String?) -> SharedRoom? {
        if let id = id, let r = rooms.first(where: { $0.id == id }) { return r }
        return rooms.first(where: { $0.id == last }) ?? rooms.first
    }
}

/// 「剛剛／3 分鐘前／2 小時前／昨天／4 天前」（同分割畫面）
func agoText(_ taken: Date, at now: Date) -> String {
    let s = now.timeIntervalSince(taken)
    if s < 60 { return "剛剛" }
    if s < 3600 { return "\(Int(s / 60)) 分鐘前" }
    if s < 86400 { return "\(Int(s / 3600)) 小時前" }
    if s < 172800 { return "昨天" }
    return "\(Int(s / 86400)) 天前"
}

extension Color {
    init(hexString: String) {
        let v = UInt32(hexString.trimmingCharacters(in: CharacterSet(charactersIn: "#")), radix: 16) ?? 0x8A7A66
        self.init(hex: v)
    }
}

/// 時間軸（靜態版和選營地版共用）：每 15 分鐘一筆（更新「N 分鐘前」和愛心），共 2 小時；App 有新資料時會主動通知重畫。
enum PetTimeline {
    static func timeline(room id: String?) -> Timeline<PetEntry> {
        let now = Date()
        let list = entries(room: id, from: now, count: 8)
        if list.isEmpty {
            // App 還沒寫過資料（還沒登入、還沒打開過）：營地＋寵物，沒有照片
            let empty = PetEntry(date: now, hearts: 5, evolution: [], photo: nil)
            return Timeline(entries: [empty], policy: .after(now.addingTimeInterval(30 * 60)))
        }
        return Timeline(entries: list, policy: .after(now.addingTimeInterval(2 * 3600)))
    }

    static func snapshot(room id: String?) -> PetEntry {
        entries(room: id, from: Date(), count: 1).first ?? .sample
    }

    static func entries(room id: String?, from start: Date, count: Int) -> [PetEntry] {
        guard let index = SharedIndex.load(), let dir = SharedIndex.dir, let room = index.room(id) else { return [] }
        func image(_ file: String) -> UIImage? {
            file.isEmpty ? nil : UIImage(contentsOfFile: dir.appendingPathComponent(file).path)
        }
        let photoImage = image(room.photo).map { Image(uiImage: $0) }
        let pet = image(room.pet.isEmpty ? "" : "art/" + room.pet).map { Image(uiImage: $0) }
        let bgUI = image(room.bg.isEmpty ? "" : "art/" + room.bg)
        return (0..<count).map { i in
            let date = start.addingTimeInterval(Double(i) * 15 * 60)
            var photo: LatestPhoto? = nil
            if let image = photoImage {
                let taken = Date(timeIntervalSince1970: Double(room.takenAt))
                photo = LatestPhoto(image: image, who: room.who, initial: room.initial,
                                    ago: room.takenAt > 0 ? agoText(taken, at: date) : "", color: Color(hexString: room.color))
            }
            var e = PetEntry(date: date, hearts: room.hearts(at: date), evolution: room.evolution, photo: photo)
            e.pet = pet
            if let bg = bgUI, bg.size.width > 0 {
                e.background = Image(uiImage: bg)
                e.backgroundAspect = bg.size.height / bg.size.width
            }
            e.plain = room.bg.isEmpty
            return e
        }
    }
}

/// iOS 15、16：不能選營地，顯示最後進的營地
struct PetProvider: TimelineProvider {
    func placeholder(in context: Context) -> PetEntry { .sample }
    func getSnapshot(in context: Context, completion: @escaping (PetEntry) -> Void) { completion(PetTimeline.snapshot(room: nil)) }
    func getTimeline(in context: Context, completion: @escaping (Timeline<PetEntry>) -> Void) { completion(PetTimeline.timeline(room: nil)) }
}

// MARK: - 選營地（iOS 17 以上：長按小工具 →「編輯小工具」）

@available(iOSApplicationExtension 17.0, *)
struct RoomEntity: AppEntity {
    static var typeDisplayRepresentation: TypeDisplayRepresentation = "營地"
    static var defaultQuery = RoomQuery()
    var id: String
    var name: String
    var displayRepresentation: DisplayRepresentation { DisplayRepresentation(title: "\(name)") }
}

@available(iOSApplicationExtension 17.0, *)
struct RoomQuery: EntityQuery {
    func all() -> [RoomEntity] {
        (SharedIndex.load()?.rooms ?? []).map { RoomEntity(id: $0.id, name: $0.name.isEmpty ? "營地" : $0.name) }
    }
    func entities(for identifiers: [String]) async throws -> [RoomEntity] { all().filter { identifiers.contains($0.id) } }
    func suggestedEntities() async throws -> [RoomEntity] { all() }
}

@available(iOSApplicationExtension 17.0, *)
struct SelectRoomIntent: WidgetConfigurationIntent {
    static var title: LocalizedStringResource = "選營地"
    static var description = IntentDescription("選小工具要顯示哪個營地；沒選就是最後進的營地。")
    @Parameter(title: "營地") var room: RoomEntity?
}

@available(iOSApplicationExtension 17.0, *)
struct RoomPetProvider: AppIntentTimelineProvider {
    func placeholder(in context: Context) -> PetEntry { .sample }
    func snapshot(for configuration: SelectRoomIntent, in context: Context) async -> PetEntry { PetTimeline.snapshot(room: configuration.room?.id) }
    func timeline(for configuration: SelectRoomIntent, in context: Context) async -> Timeline<PetEntry> { PetTimeline.timeline(room: configuration.room?.id) }
}

// MARK: - 樣式

enum Palette {
    static let heartFull = Color(hex: 0xF06B5B)
    static let heartEmpty = Color(hex: 0xE6D9C3)
    /// 五色進化條（同 5.5）：美食、自然、城市、生活人物、寵物
    static let evolution: [Color] = [
        Color(hex: 0xF29A3A), Color(hex: 0x6FA45F), Color(hex: 0x6F8FE0), Color(hex: 0xD78AD0), Color(hex: 0xE8C33A),
    ]
    static let petShadow = Color(red: 30 / 255, green: 45 / 255, blue: 20 / 255).opacity(0.3)
}

extension Color {
    init(hex: UInt32) {
        self.init(red: Double((hex >> 16) & 0xFF) / 255, green: Double((hex >> 8) & 0xFF) / 255, blue: Double(hex & 0xFF) / 255)
    }
}

// MARK: - 元件

/// 愛心形狀（14 × 13）
struct HeartShape: Shape {
    func path(in r: CGRect) -> Path {
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + x * r.width, y: r.minY + y * r.height) }
        var path = Path()
        path.move(to: p(0.5, 0.96))
        path.addCurve(to: p(0.04, 0.4), control1: p(0.3, 0.78), control2: p(0.04, 0.62))
        path.addCurve(to: p(0.5, 0.2), control1: p(0.04, 0.06), control2: p(0.42, 0.0))
        path.addCurve(to: p(0.96, 0.4), control1: p(0.58, 0.0), control2: p(0.96, 0.06))
        path.addCurve(to: p(0.5, 0.96), control1: p(0.96, 0.62), control2: p(0.7, 0.78))
        path.closeSubpath()
        return path
    }
}

/// 一顆愛心：fill 0～1（半顆時左半邊是滿的），白邊 1.2
struct HeartView: View {
    let fill: Double

    var body: some View {
        ZStack {
            HeartShape().fill(Palette.heartEmpty)
            HeartShape().fill(Palette.heartFull)
                .mask(
                    HStack(spacing: 0) {
                        Rectangle().frame(width: 14 * CGFloat(fill))
                        Spacer(minLength: 0)
                    }
                )
            HeartShape().stroke(Color.white, lineWidth: 1.2)
        }
        .frame(width: 14, height: 13)
    }
}

/// 5 顆愛心，間距 2；沒有底框，整組陰影 0 1 2 rgba(0,0,0,0.35)
struct HeartsRow: View {
    let hearts: Double

    var body: some View {
        HStack(spacing: 2) {
            ForEach(0..<5, id: \.self) { i in
                HeartView(fill: min(1, max(0, hearts - Double(i))))
            }
        }
        .compositingGroup()
        .shadow(color: Color.black.opacity(0.35), radius: 1, x: 0, y: 1)
    }
}

/// 進化條 96 × 8：圓角 4、軌道白 75%、五色分段（段間隔 1），長度＝已餵張數／100，不寫數字
struct EvolutionBar: View {
    let counts: [Double]
    static let width: CGFloat = 96
    static let target: Double = 100

    var body: some View {
        let total = counts.reduce(0, +)
        let filled = EvolutionBar.width * CGFloat(min(total, EvolutionBar.target) / EvolutionBar.target)
        let used = counts.indices.filter { counts[$0] > 0 }
        // 段與段緊貼、中間不留白（設計 2026-11-08 改）
        let available = filled

        return ZStack(alignment: .leading) {
            RoundedRectangle(cornerRadius: 4).fill(Color.white.opacity(0.75))
            HStack(spacing: 0) {
                ForEach(used, id: \.self) { i in
                    Rectangle()
                        .fill(Palette.evolution[i % Palette.evolution.count])
                        .frame(width: total > 0 ? available * CGFloat(counts[i]) / CGFloat(total) : 0)
                }
            }
        }
        .frame(width: EvolutionBar.width, height: 8)
        .clipShape(RoundedRectangle(cornerRadius: 4))
    }
}

/// 寵物＋腳下半透明橢圓陰影
struct PetView: View {
    let size: CGSize
    let shadow: CGSize
    var image: Image? = nil

    var body: some View {
        ZStack(alignment: .bottom) {
            Ellipse()
                .fill(Palette.petShadow)
                .frame(width: shadow.width, height: shadow.height)
                .offset(y: shadow.height / 2 - 2)
            (image ?? Image("Pet"))
                .resizable()
                .scaledToFit()
                .frame(width: size.width, height: size.height)
        }
        .frame(width: size.width, height: size.height)
    }
}

/// 滿版營地底圖：寬度撐滿，往上偏移看到地面（設計稿 WidgetC：338 寬時圖高 668、往上 340）
struct CampBackground: View {
    var image: Image? = nil
    var aspect: CGFloat = 1364.0 / 690.0
    var plain = false

    var body: some View {
        if plain {
            Color(hex: 0xFFF8EC) // 新空間的蛋還沒開：素色底（同 App）
        } else {
            photoBackground
        }
    }

    var photoBackground: some View {
        GeometryReader { g in
            let w = g.size.width
            let h = w * aspect // 底圖比例
            (image ?? Image("CampBackground"))
                .resizable()
                .frame(width: w, height: h)
                .offset(y: -h * 340 / 668)
                .frame(width: w, height: g.size.height, alignment: .top)
                .clipped()
        }
    }
}

/// 長方形右邊的拍立得：寬 104、內距 6 6 7、圓角 4、陰影 0 4 12 rgba(0,0,0,0.3)、轉 4°；
/// 照片 92 × 92（圓角 2）；下面「頭像 13 圓＋小美・3 分鐘前」9 Black #8A6A4E
struct PolaroidView: View {
    let photo: LatestPhoto

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            photo.image
                .resizable()
                .scaledToFill()
                .frame(width: 92, height: 92)
                .clipShape(RoundedRectangle(cornerRadius: 2))
            HStack(spacing: 4) {
                Circle()
                    .fill(photo.color)
                    .frame(width: 13, height: 13)
                    .overlay(Text(photo.initial).font(.system(size: 8, weight: .black)).foregroundColor(.white))
                Text(photo.ago.isEmpty ? photo.who : "\(photo.who)・\(photo.ago)")
                    .font(.system(size: 9, weight: .black))
                    .foregroundColor(Color(hex: 0x8A6A4E))
                    .lineLimit(1)
            }
        }
        .padding(EdgeInsets(top: 6, leading: 6, bottom: 7, trailing: 6))
        .frame(width: 104, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 4).fill(Color(hex: 0xFFFCF4)))
        .shadow(color: Color.black.opacity(0.3), radius: 6, x: 0, y: 4)
        .rotationEffect(.degrees(4))
    }
}

/// 正方形：滿版最新照片＋下方 64 漸層變暗（讓寵物看得清楚）
struct PhotoBackground: View {
    let photo: LatestPhoto

    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .bottom) {
                photo.image
                    .resizable()
                    .scaledToFill()
                    .frame(width: g.size.width, height: g.size.height)
                    .clipped()
                LinearGradient(colors: [Color.black.opacity(0), Color.black.opacity(0.35)], startPoint: .top, endPoint: .bottom)
                    .frame(height: 64 * g.size.height / 158)
            }
        }
    }
}

// MARK: - 畫面

struct BlockPetWidgetView: View {
    @Environment(\.widgetFamily) var family
    let entry: PetEntry

    var body: some View {
        if family == .systemSmall, let photo = entry.photo {
            smallWithPhoto(photo)
        } else {
            camp
        }
    }

    /// 營地畫面：長方形（有照片時寵物在 (87, 62)、右邊拍立得；沒有照片寵物置中），或沒有照片的正方形
    var camp: some View {
        FullBleed {
            GeometryReader { g in
                let medium = family == .systemMedium
                let photo = medium ? entry.photo : nil
                // 設計稿：長方形寵物 84 × 74、上緣 y 62、左 87（有照片時；338 × 158）；正方形 88 × 76、上緣 y 46、置中
                let pet = medium ? CGSize(width: 84, height: 74) : CGSize(width: 88, height: 76)
                let shadow = medium ? CGSize(width: 74, height: 11) : CGSize(width: 72, height: 11)
                let sx = g.size.width / (medium ? 338 : 158)
                let sy = g.size.height / 158
                let top = (medium ? 62 : 46) * sy
                let petX = photo != nil ? (87 + pet.width / 2) * sx : g.size.width / 2

                ZStack(alignment: .topLeading) {
                    PetView(size: pet, shadow: shadow, image: entry.pet)
                        .position(x: petX, y: top + pet.height / 2)

                    if let photo = photo {
                        // 拍立得左上 (218, 22)，寬 104；高度約 92 + 6 + 7 + 4 + 13 = 122
                        PolaroidView(photo: photo)
                            .position(x: (218 + 52) * sx, y: (22 + 61) * sy)
                    }

                    VStack(alignment: .leading, spacing: 5) {
                        HeartsRow(hearts: entry.hearts)
                        if medium { EvolutionBar(counts: entry.evolution) }
                    }
                    .padding(.leading, 12)
                    .padding(.top, 12)
                }
                .frame(width: g.size.width, height: g.size.height, alignment: .topLeading)
            }
        }
        .widgetBackground { CampBackground(image: entry.background, aspect: entry.backgroundAspect, plain: entry.plain) }
    }

    /// 正方形（WidgetS）：滿版營地最新照片＋左下小小的寵物（48 × 41，左 8、下 12；腳下陰影 40 × 7，左 12、下 9）
    func smallWithPhoto(_ photo: LatestPhoto) -> some View {
        FullBleed {
            GeometryReader { g in
                ZStack(alignment: .bottomLeading) {
                    Color.clear
                    Ellipse()
                        .fill(Color.black.opacity(0.3))
                        .frame(width: 40, height: 7)
                        .padding(.leading, 12)
                        .padding(.bottom, 9)
                    (entry.pet ?? Image("Pet"))
                        .resizable()
                        .scaledToFit()
                        .frame(width: 48, height: 41)
                        .shadow(color: Color.black.opacity(0.3), radius: 1, x: 0, y: 1)
                        .padding(.leading, 8)
                        .padding(.bottom, 12)
                }
                .frame(width: g.size.width, height: g.size.height)
            }
        }
        .widgetBackground { PhotoBackground(photo: photo) }
    }
}

// MARK: - iOS 15～16／17 相容

extension View {
    /// iOS 17 以上用 containerBackground（系統規定的寫法）；15～16 用一般背景。
    @ViewBuilder
    func widgetBackground<B: View>(@ViewBuilder _ background: () -> B) -> some View {
        if #available(iOSApplicationExtension 17.0, *) {
            containerBackground(for: .widget) { background() }
        } else {
            self.background(background())
        }
    }
}

/// iOS 17 起小工具內容有系統內距（content margins），這裡抵掉，讓位置照設計稿從邊緣算起；15～16 沒有內距。
struct FullBleed<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        if #available(iOSApplicationExtension 17.0, *) {
            MarginCancel(content: content)
        } else {
            content()
        }
    }
}

@available(iOSApplicationExtension 17.0, *)
private struct MarginCancel<Content: View>: View {
    @Environment(\.widgetContentMargins) var margins
    let content: () -> Content

    var body: some View {
        content().padding(EdgeInsets(top: -margins.top, leading: -margins.leading, bottom: -margins.bottom, trailing: -margins.trailing))
    }
}

// MARK: - Widget

/// iOS 15、16：顯示最後進的營地（kind 不一樣；iOS 17 以上不出現在小工具清單，改用下面選營地的版本）
struct BlockPetWidget: Widget {
    let kind = "BlockPetWidgetBasic"

    static var families: [WidgetFamily] {
        if #available(iOSApplicationExtension 17.0, *) { return [] }
        return [.systemSmall, .systemMedium]
    }

    var body: some WidgetConfiguration {
        StaticConfiguration(kind: kind, provider: PetProvider()) { entry in
            BlockPetWidgetView(entry: entry)
        }
        .configurationDisplayName("BlockPet")
        .description("在桌面看看你的寵物和營地。")
        .supportedFamilies(BlockPetWidget.families)
    }
}

/// iOS 17 以上：沿用原本的 kind（已經放在桌面的不會不見），長按「編輯小工具」可以選營地
@available(iOSApplicationExtension 17.0, *)
struct BlockPetRoomWidget: Widget {
    let kind = "BlockPetWidget"

    var body: some WidgetConfiguration {
        AppIntentConfiguration(kind: kind, intent: SelectRoomIntent.self, provider: RoomPetProvider()) { entry in
            BlockPetWidgetView(entry: entry)
        }
        .configurationDisplayName("BlockPet")
        .description("在桌面看看你的寵物和營地。長按「編輯小工具」可以選營地。")
        .supportedFamilies([.systemSmall, .systemMedium])
    }
}

@main
struct BlockPetWidgets: WidgetBundle {
    var body: some Widget {
        BlockPetWidget()
        if #available(iOSApplicationExtension 17.0, *) {
            BlockPetRoomWidget()
        }
    }
}

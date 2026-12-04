import Foundation

enum Kind: String, Codable, CaseIterable {
    case clock, calendar, note, panel
    var name: String {
        switch self {
        case .clock: return "Clock"
        case .calendar: return "Calendar"
        case .note: return "Note"
        case .panel: return "Desktop panel"
        }
    }
    var glyph: String {
        switch self {
        case .clock: return "clock"
        case .calendar: return "calendar"
        case .note: return "note.text"
        case .panel: return "rectangle.dashed"
        }
    }
}
enum Style: String, Codable, CaseIterable {
    case glass, ink, clear, paper
    var name: String { rawValue.capitalized }
}
struct Tile: Codable, Equatable, Identifiable {
    var id = UUID()
    var kind: Kind
    var style: Style
    var text = ""
    var x: Double
    var y: Double
    var width: Double
    var height: Double
    var display: UInt32? = nil
    var font = 22.0
    var opacity = 1.0

    static func make(_ kind: Kind, offset: Int = 0) -> Tile {
        let n = Double(offset % 8) * 0.045
        switch kind {
        case .clock: return Tile(kind: kind, style: .clear, x: 0.08+n, y: 0.12+n, width: 290, height: 142)
        case .calendar: return Tile(kind: kind, style: .glass, x: 0.08+n, y: 0.42+n, width: 300, height: 286)
        case .note: return Tile(kind: kind, style: .paper, text: "Make this space yours.", x: 0.62+n, y: 0.19+n, width: 230, height: 180)
        case .panel: return Tile(kind: kind, style: .glass, text: "Workspace", x: 0.53+n, y: 0.57+n, width: 340, height: 204)
        }
    }
    func normalized() -> Tile {
        var t = self
        func clamp(_ value: Double, _ lower: Double, _ upper: Double, _ fallback: Double) -> Double {
            value.isFinite ? min(upper, max(lower, value)) : fallback
        }
        t.x = clamp(x, 0, 1, 0.1); t.y = clamp(y, 0, 1, 0.1)
        let minimumWidth: Double = kind == .calendar ? 215 : 140
        let minimumHeight: Double = kind == .calendar ? 240 : 75
        t.width = clamp(width, minimumWidth, 1200, 280)
        t.height = clamp(height, minimumHeight, 850, 260)
        t.font = clamp(font, 11, 64, 22); t.opacity = clamp(opacity, 0.2, 1, 1)
        t.text = String(text.prefix(6000))
        return t
    }
    func frame(inside area: CGRect) -> CGRect {
        let t = normalized()
        let w = min(area.width, t.width), h = min(area.height, t.height)
        return CGRect(x: area.minX + (area.width-w) * t.x,
                      y: area.minY + (area.height-h) * (1-t.y), width: w, height: h)
    }
}
struct Profile: Codable, Equatable {
    let schema: Int
    var tiles: [Tile]
    var presets: [Tile]
    static let maxTiles = 48
    static let starter = Profile(schema: 1, tiles: [Tile.make(.clock), Tile.make(.calendar)], presets: [])
    func sanitized() -> Profile {
        func unique(_ input: [Tile]) -> [Tile] {
            var ids = Set<UUID>()
            return input.prefix(Self.maxTiles).filter { ids.insert($0.id).inserted }.map { $0.normalized() }
        }
        return Profile(schema: 1, tiles: unique(tiles), presets: unique(presets))
    }
    static func load(from url: URL) throws -> Profile {
        let data = try FileHandle(forReadingFrom: url)
        defer { try? data.close() }
        guard let bytes = try data.read(upToCount: 2_000_001), bytes.count <= 2_000_000 else { throw LayoutError.invalidFile }
        let profile = try JSONDecoder().decode(Profile.self, from: bytes)
        guard profile.schema == 1 else { throw LayoutError.unsupportedVersion }
        return profile.sanitized()
    }
    func save(to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .prettyPrinted]
        try encoder.encode(sanitized()).write(to: url, options: .atomic)
    }
}
enum LayoutError: Error { case invalidFile, unsupportedVersion }

func runLayoutChecks() throws {
    let t = Tile.make(.panel)
    let target = CGRect(x: -1440, y: 30, width: 1440, height: 900)
    precondition(target.contains(t.frame(inside: target)))
    precondition(target.contains(t.frame(inside: CGRect(x: -1440, y: 30, width: 190, height: 100))))
    var corrupt = t
    corrupt.x = -20; corrupt.y = .infinity; corrupt.font = 100
    let normalized = corrupt.normalized()
    precondition(normalized.x == 0 && normalized.y == 0.1 && normalized.font == 64)
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("slot-check-" + UUID().uuidString)
    defer { try? FileManager.default.removeItem(at: dir) }
    let url = dir.appendingPathComponent("profile.json")
    let profile = Profile(schema: 1, tiles: [t, t], presets: [t, t])
    try profile.save(to: url)
    let restored = try Profile.load(from: url)
    precondition(restored == Profile(schema: 1, tiles: [t], presets: [t]))
    var next = t
    next.id = UUID()
    next.text = "Отдельный виджет"
    try Profile(schema: 1, tiles: [t, next], presets: [t]).save(to: url)
    let replaced = try Profile.load(from: url)
    precondition(replaced.tiles.count == 2 && replaced.tiles.last?.text == "Отдельный виджет")
    try Profile(schema: 2, tiles: [], presets: []).save(to: url)
    try Data("{\"schema\":2,\"tiles\":[],\"presets\":[]}".utf8).write(to: url, options: .atomic)
    do { _ = try Profile.load(from: url); preconditionFailure("Accepted an unsupported schema") }
    catch LayoutError.unsupportedVersion { }
}

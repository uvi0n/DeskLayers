import AppKit
import SwiftUI

struct TileArt: View {
    let tile: Tile
    private var foreground: Color { tile.style == .paper ? Color(red: 0.19, green: 0.14, blue: 0.075) : .white }
    var body: some View {
        GeometryReader { geo in
            let round = RoundedRectangle(cornerRadius: 22, style: .continuous)
            ZStack {
                switch tile.style {
                case .glass: round.fill(.ultraThinMaterial).environment(\.colorScheme, .dark)
                case .ink: round.fill(Color(red: 0.064, green: 0.08, blue: 0.11))
                case .clear: Color.clear
                case .paper: round.fill(Color(red: 1, green: 0.90, blue: 0.57))
                }
                if tile.style == .glass {
                    round.fill(LinearGradient(colors: [.white.opacity(0.13), .clear], startPoint: .top, endPoint: .bottomTrailing))
                    round.strokeBorder(.white.opacity(0.18), lineWidth: 1)
                }
                content(geo.size)
                    .padding(16)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: tile.kind == .clock ? .center : .topLeading)
                    .foregroundStyle(foreground)
            }.clipShape(round)
        }.opacity(tile.opacity)
    }
    @ViewBuilder private func content(_ size: CGSize) -> some View {
        switch tile.kind {
        case .clock:
            TimelineView(.everyMinute) { ctx in
                VStack(spacing: 0) {
                    Text(ctx.date, style: .time)
                        .font(.system(size: min(112, min(size.height * 0.57, size.width * 0.295)), weight: .semibold, design: .rounded))
                        .monospacedDigit().lineLimit(1).minimumScaleFactor(0.4)
                    Text(ctx.date.formatted(.dateTime.weekday(.wide).day().month(.wide)))
                        .font(.system(size: min(tile.font, size.height * 0.20), weight: .medium)).opacity(0.78)
                        .lineLimit(1).minimumScaleFactor(0.6)
                }.shadow(color: .black.opacity(tile.style == .clear ? 0.65 : 0), radius: 5, y: 1)
            }
        case .calendar:
            TimelineView(.periodic(from: .now, by: 60)) { ctx in CalendarArt(now: ctx.date) }
        case .note:
            Text(tile.text).font(.system(size: tile.font, design: .rounded)).frame(maxWidth: .infinity, alignment: .leading)
        case .panel:
            Text(tile.text).font(.system(size: tile.font, weight: .semibold, design: .rounded)).lineLimit(2)
        }
    }
}

struct CalendarArt: View {
    let now: Date
    var body: some View {
        let calendar = Calendar.current
        let first = calendar.dateInterval(of: .month, for: now)?.start ?? now
        let start = (calendar.component(.weekday, from: first) - calendar.firstWeekday + 7) % 7
        let count = calendar.range(of: .day, in: .month, for: now)?.count ?? 0
        let symbols = calendar.veryShortStandaloneWeekdaySymbols
        let columns = Array(repeating: GridItem(.flexible(), spacing: 4), count: 7)
        VStack(alignment: .leading, spacing: 8) {
            Text(now.formatted(.dateTime.month(.wide).year())).font(.title3.weight(.semibold))
                .lineLimit(1).minimumScaleFactor(0.65)
            LazyVGrid(columns: columns, spacing: 3) {
                ForEach(0..<7) { i in
                    Text(symbols[(i + calendar.firstWeekday - 1) % 7]).font(.caption2.weight(.semibold))
                        .opacity(0.65).frame(maxWidth: .infinity)
                }
                ForEach(0..<42) { i in
                    let day = i - start + 1
                    if day > 0 && day <= count {
                        let date = calendar.date(byAdding: .day, value: day - 1, to: first) ?? now
                        let today = calendar.isDate(date, inSameDayAs: now)
                        Text(day.formatted()).font(.system(size: 12, weight: today ? .bold : .medium, design: .monospaced))
                            .foregroundStyle(calendar.isDateInWeekend(date) ? Color(red: 1, green: 0.49, blue: 0.49) : Color.primary)
                            .frame(maxWidth: .infinity, minHeight: 20)
                            .background { if today { RoundedRectangle(cornerRadius: 5).strokeBorder(Color.accentColor, lineWidth: 1.5) } }
                            .accessibilityAddTraits(today ? .isSelected : [])
                    } else { Color.clear.frame(height: 20).accessibilityHidden(true) }
                }
            }
        }.environment(\.colorScheme, .dark)
    }
}

struct Studio: View {
    @ObservedObject var model: StudioModel
    @State private var removing: UUID?
    var body: some View {
        HStack(spacing: 0) {
            sidebar.frame(width: 235)
            Divider()
            if let tile = model.selected {
                editor(tile).frame(maxWidth: .infinity)
            } else {
                VStack(spacing: 12) {
                    Image(systemName: "square.on.square").font(.largeTitle).foregroundStyle(.secondary)
                    Text("Make your desktop yours").font(.title2.weight(.semibold))
                    Text("Add a widget from the library to get started.").foregroundStyle(.secondary)
                }.frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }.background(Color(nsColor: .windowBackgroundColor))
         .alert("Remove this widget?", isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })) {
             Button("Remove", role: .destructive) { if let id = removing { model.remove(id) }; removing = nil }
             Button("Cancel", role: .cancel) { removing = nil }
         } message: { Text("Saved presets are not affected.") }
    }
    var sidebar: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 12) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 40, height: 40)
                VStack(alignment: .leading, spacing: 2) {
                    Text("Slot").font(.system(size: 23, weight: .bold, design: .rounded))
                    Text("macOS Preview").font(.caption).foregroundStyle(.secondary)
                }
            }.padding(.horizontal, 12).padding(.top, 14)
            ScrollView {
                VStack(alignment: .leading, spacing: 6) {
                    Text("ON YOUR DESKTOP").font(.caption2.weight(.bold)).foregroundStyle(.secondary).padding(.leading, 7)
                    ForEach(model.profile.tiles) { t in
                        Button { model.selection = t.id } label: {
                            Label(t.kind.name, systemImage: t.kind.glyph)
                                .frame(maxWidth: .infinity, alignment: .leading).padding(8)
                                .background(t.id == model.selection ? Color.accentColor.opacity(0.20) : .clear, in: RoundedRectangle(cornerRadius: 7))
                        }.buttonStyle(.plain)
                    }
                    if !model.profile.presets.isEmpty {
                        Text("SAVED PRESETS").font(.caption2.weight(.bold)).foregroundStyle(.secondary).padding([.top, .leading], 7)
                        ForEach(model.profile.presets) { preset in
                            HStack {
                                Button { model.add(preset) } label: { Label(preset.kind.name + " · " + preset.style.name, systemImage: "plus") }
                                    .buttonStyle(.plain).disabled(model.isFull)
                                Spacer()
                                Button { model.removePreset(preset.id) } label: { Image(systemName: "xmark.circle") }
                                    .buttonStyle(.borderless).accessibilityLabel("Remove preset").help("Remove preset")
                            }.padding(7)
                        }
                    }
                }.padding(.horizontal, 9)
            }
            Menu {
                ForEach(Kind.allCases, id: \.self) { kind in
                    Button { model.add(Tile.make(kind, offset: model.profile.tiles.filter { $0.kind == kind }.count)) } label: {
                        Label(kind.name, systemImage: kind.glyph)
                    }
                }
            } label: { Label("Add widget", systemImage: "plus").frame(maxWidth: .infinity) }
            .disabled(model.isFull).padding([.horizontal, .bottom], 12)
        }.background(Color(nsColor: .controlBackgroundColor))
    }
    func editor(_ tile: Tile) -> some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                HStack {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(tile.kind.name).font(.title.weight(.semibold))
                        Text("Appearance & placement").font(.callout).foregroundStyle(.secondary)
                    }
                    Spacer()
                    Button { model.savePreset(tile) } label: { Label("Save preset", systemImage: "bookmark") }
                        .disabled(model.profile.presets.count >= Profile.maxTiles)
                    Button(role: .destructive) { removing = tile.id } label: { Image(systemName: "trash") }
                        .accessibilityLabel("Remove widget").help("Remove widget")
                }
                GeometryReader { geo in
                    let scale = min(1, max(0.06, min((geo.size.width-24)/tile.width, (geo.size.height-20)/tile.height)))
                    ZStack {
                        RoundedRectangle(cornerRadius: 14).fill(LinearGradient(colors: [Color(red: 0.10, green: 0.24, blue: 0.36), Color(red: 0.10, green: 0.10, blue: 0.23)], startPoint: .topLeading, endPoint: .bottomTrailing))
                        TileArt(tile: tile).frame(width: tile.width, height: tile.height).scaleEffect(scale)
                    }.clipped()
                }.frame(height: 224).accessibilityLabel("Widget preview")
                HStack {
                    Picker("Style", selection: binding(tile, \.style)) {
                        ForEach(Style.allCases, id: \.self) { Text($0.name).tag($0) }
                    }
                    Picker("Display", selection: binding(tile, \.display)) {
                        Text("Primary display").tag(UInt32?.none)
                        ForEach(model.displays) { d in Text(d.name).tag(Optional(d.id)) }
                        if let id = tile.display, !model.displays.contains(where: { $0.id == id }) {
                            Text("Disconnected display").tag(Optional(id))
                        }
                    }
                }
                if tile.kind == .note || tile.kind == .panel {
                    TextField(tile.kind == .panel ? "Caption" : "Text", text: binding(tile, \.text), axis: .vertical)
                        .textFieldStyle(.roundedBorder).lineLimit(2...5)
                    scale("Font size", tile, \.font, 11...64, unit: " pt")
                }
                scale("Opacity", tile, \.opacity, 0.2...1, factor: 100, unit: "%")
                scale("Horizontal position", tile, \.x, 0...1, factor: 100, unit: "%")
                scale("Vertical position", tile, \.y, 0...1, factor: 100, unit: "%")
                scale("Width", tile, \.width, (tile.kind == .calendar ? 215.0 : 140.0)...1200, unit: " pt")
                scale("Height", tile, \.height, (tile.kind == .calendar ? 240.0 : 75.0)...850, unit: " pt")
                if let error = model.saveError {
                    Text(error).font(.caption).foregroundStyle(Color.orange)
                }
            }.padding(22)
        }
    }
    func binding<T>(_ tile: Tile, _ path: WritableKeyPath<Tile, T>) -> Binding<T> {
        Binding(get: { (model.profile.tiles.first { $0.id == tile.id } ?? tile)[keyPath: path] },
                set: { value in model.change(tile.id) { $0[keyPath: path] = value } })
    }
    func scale(_ name: String, _ tile: Tile, _ path: WritableKeyPath<Tile, Double>, _ range: ClosedRange<Double>, factor: Double = 1, unit: String) -> some View {
        HStack {
            Text(name).frame(width: 138, alignment: .leading)
            Slider(value: binding(tile, path), in: range).accessibilityLabel(name)
            Text(String(Int(tile[keyPath: path] * factor)) + unit).monospacedDigit()
                .frame(width: 58, alignment: .trailing).foregroundStyle(.secondary)
        }
    }
}

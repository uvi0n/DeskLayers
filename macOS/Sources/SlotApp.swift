import AppKit
import CoreGraphics
import SwiftUI

struct DisplayChoice: Identifiable {
    let id: UInt32
    let name: String
}
extension NSScreen {
    var slotID: UInt32? { (deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value }
}
@MainActor
final class StudioModel: ObservableObject {
    @Published private(set) var profile = Profile.starter
    @Published var selection: UUID?
    @Published private(set) var displays: [DisplayChoice] = []
    @Published private(set) var saveError: String?
    var onDesktopChange: (() -> Void)?
    private let file: URL
    private var saveTimer: Timer?
    private var writeEnabled = true
    var selected: Tile? { profile.tiles.first { $0.id == selection } }
    var isFull: Bool { profile.tiles.count >= Profile.maxTiles }

    init(file: URL) {
        self.file = file
        if FileManager.default.fileExists(atPath: file.path) {
            do { profile = try Profile.load(from: file) }
            catch {
                writeEnabled = false
                saveError = "Could not read the saved layout. The existing file is untouched; changes in this session will not be saved."
            }
        }
        selection = profile.tiles.first?.id
        updateDisplays()
    }
    func updateDisplays() {
        displays = NSScreen.screens.compactMap { screen in screen.slotID.map { DisplayChoice(id: $0, name: screen.localizedName) } }
    }
    func add(_ prototype: Tile) {
        guard !isFull else { return }
        var copy = prototype
        copy.id = UUID()
        profile.tiles.append(copy.normalized())
        selection = copy.id
        changed()
    }
    func change(_ id: UUID, _ edit: (inout Tile) -> Void) {
        guard let i = profile.tiles.firstIndex(where: { $0.id == id }) else { return }
        var copy = profile.tiles[i]
        edit(&copy); copy = copy.normalized()
        guard copy != profile.tiles[i] else { return }
        profile.tiles[i] = copy
        changed()
    }
    func remove(_ id: UUID) {
        profile.tiles.removeAll { $0.id == id }
        if selection == id { selection = profile.tiles.first?.id }
        changed()
    }
    func savePreset(_ tile: Tile) {
        guard profile.presets.count < Profile.maxTiles else { return }
        var copy = tile
        copy.id = UUID()
        profile.presets.append(copy)
        changed()
    }
    func removePreset(_ id: UUID) {
        profile.presets.removeAll { $0.id == id }
        changed()
    }
    private func changed() {
        onDesktopChange?()
        saveTimer?.invalidate()
        guard writeEnabled else { return }
        saveTimer = Timer.scheduledTimer(withTimeInterval: 0.32, repeats: false) { [weak self] _ in
            Task { @MainActor in self?.flush() }
        }
    }
    func flush() {
        guard saveTimer != nil, writeEnabled else { return }
        saveTimer?.invalidate()
        saveTimer = nil
        do {
            try profile.save(to: file)
            saveError = nil
        } catch { saveError = "Could not save your layout. Check available space and folder permissions." }
    }
}

final class TileWindow: NSWindow {
    static let desktopLevel = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) - 1)
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    init(frame: CGRect) {
        super.init(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        isReleasedWhenClosed = false
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        ignoresMouseEvents = true
        hidesOnDeactivate = false
        level = Self.desktopLevel
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        animationBehavior = .none
        isExcludedFromWindowsMenu = true
    }
}

@MainActor
final class SlotDelegate: NSObject, NSApplicationDelegate {
    private var main: NSWindow?
    private let startupTest = CommandLine.arguments.contains("--startup-test")
    private var status: NSStatusItem?
    private var model: StudioModel?
    private var tiles: [UUID: (Tile, TileWindow)] = [:]

    func applicationDidFinishLaunching(_ notification: Notification) {
        let home = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        let profileURL = startupTest
            ? FileManager.default.temporaryDirectory.appendingPathComponent("slot-startup-" + UUID().uuidString)
            : home.appendingPathComponent("Slot macOS/Layout.json")
        let store = StudioModel(file: profileURL)
        store.onDesktopChange = { [weak self] in self?.refreshDesktop() }
        model = store
        setupMenu()
        NotificationCenter.default.addObserver(self, selector: #selector(displaysChanged), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        refreshDesktop()
        showStudio()
        if startupTest {
            DispatchQueue.main.async { [weak self] in
                guard let self else { preconditionFailure("Missing application delegate") }
                precondition(self.main?.isVisible == true && self.status?.menu?.items.count == 3)
                precondition(self.tiles.count == (NSScreen.screens.isEmpty ? 0 : 2))
                let ids = Set(store.profile.tiles.map { $0.id })
                store.add(Tile.make(.panel))
                let added = store.profile.tiles.first { !ids.contains($0.id) }
                precondition(added?.kind == .panel)
                store.flush()
                let restored = try? Profile.load(from: profileURL)
                precondition(restored == store.profile)
                try? FileManager.default.removeItem(at: profileURL)
                print("SLOT_STARTUP_OK")
                NSApp.terminate(nil)
            }
        }
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { showStudio(); return false }
    func applicationWillTerminate(_ notification: Notification) { model?.flush() }

    @objc private func displaysChanged() {
        model?.updateDisplays()
        refreshDesktop()
    }
    private func setupMenu() {
        let systemMenu = NSMenu()
        let root = NSMenuItem()
        systemMenu.addItem(root)
        NSApp.mainMenu = systemMenu
        let appMenu = NSMenu()
        root.submenu = appMenu
        appMenu.addItem(withTitle: "About Slot", action: #selector(NSApplication.orderFrontStandardAboutPanel(_:)), keyEquivalent: "")
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: "Quit Slot", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")

        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = NSImage(systemSymbolName: "square.on.square", accessibilityDescription: "Slot")
        let menu = NSMenu()
        let editorItem = NSMenuItem(title: "Open Slot", action: #selector(showStudio), keyEquivalent: "")
        editorItem.target = self
        menu.addItem(editorItem)
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit Slot", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "")
        item.menu = menu
        status = item
    }
    @objc private func showStudio() {
        guard let store = model else { return }
        if main == nil {
            let win = NSWindow(contentRect: CGRect(x: 0, y: 0, width: 900, height: 700),
                               styleMask: [.titled, .closable, .miniaturizable, .resizable],
                               backing: .buffered, defer: false)
            win.isReleasedWhenClosed = false
            win.title = "Slot for macOS"
            win.minSize = CGSize(width: 710, height: 480)
            win.contentView = NSHostingView(rootView: Studio(model: store))
            win.center()
            main = win
        }
        NSApp.activate(ignoringOtherApps: true)
        main?.makeKeyAndOrderFront(nil)
    }
    private func refreshDesktop() {
        guard let store = model else { return }
        let screens = NSScreen.screens
        var live = Set<UUID>()
        for tile in store.profile.tiles {
            let screen = tile.display.map { wanted in screens.first { $0.slotID == wanted } } ?? screens.first
            guard let screen else { continue } // Never move a disconnected monitor's widgets to another screen.
            let frame = tile.frame(inside: screen.visibleFrame)
            live.insert(tile.id)
            if let (prior, win) = tiles[tile.id] {
                if prior != tile {
                    win.contentView = NSHostingView(rootView: TileArt(tile: tile))
                    tiles[tile.id] = (tile, win)
                }
                if win.frame != frame { win.setFrame(frame, display: true) }
            } else {
                let win = TileWindow(frame: frame)
                win.contentView = NSHostingView(rootView: TileArt(tile: tile))
                win.orderFrontRegardless()
                tiles[tile.id] = (tile, win)
            }
        }
        for id in Array(tiles.keys) where !live.contains(id) {
            tiles.removeValue(forKey: id)?.1.close()
        }
    }
}

@main
struct SlotApp {
    @MainActor static func main() throws {
        if CommandLine.arguments.contains("--self-test") {
            try runLayoutChecks()
            print("SLOT_LAYOUT_OK")
            return
        }
        let app = NSApplication.shared
        if CommandLine.arguments.contains("--window-test") {
            let win = TileWindow(frame: CGRect(x: 80, y: 80, width: 230, height: 150))
            win.contentView = NSHostingView(rootView: TileArt(tile: Tile.make(.panel)))
            win.contentView?.layoutSubtreeIfNeeded()
            precondition(win.ignoresMouseEvents && !win.canBecomeKey && !win.isOpaque)
            precondition(win.level.rawValue > Int(CGWindowLevelForKey(.desktopWindow)))
            precondition(win.level.rawValue < Int(CGWindowLevelForKey(.desktopIconWindow)))
            precondition(win.level.rawValue < NSWindow.Level.normal.rawValue)
            print("SLOT_WINDOW_OK")
            return
        }
        app.setActivationPolicy(.regular)
        let delegate = SlotDelegate()
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}

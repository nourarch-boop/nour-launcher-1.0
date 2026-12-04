/*
    PearLauncher — self-contained app launcher dock integration for PearDock.
    Inlines all PearLauncher UI so Kicker context variables stay in scope.
*/

import QtQuick
import QtCore
import QtQuick.Layouts
import QtQuick.Controls
import Qt5Compat.GraphicalEffects
import org.kde.plasma.plasmoid
import org.kde.plasma.core as PlasmaCore
import org.kde.plasma.components 3.0 as PlasmaComponents
import org.kde.plasma.extras as PlasmaExtras
import org.kde.plasma.plasma5support as Plasma5Support
import org.kde.kirigami as Kirigami
import org.kde.ksvg as KSvg
import org.kde.plasma.private.kicker 0.1 as Kicker

import "../code/DockZoom.js" as DockZoom
import "../code/TaskTools.js" as TaskTools
import "launchertools.js" as Tools

Item {
    id: launcherIntegration

    required property var tasksRoot
    required property var dockRef
    required property int dockIndex

    readonly property bool isDockDecorator: true
    readonly property string title: i18n("App Launcher")

    // ── Kicker context objects (must be id-accessible from inline sub-items) ──
    Settings {
        id: launcherLayoutSettings
        category: "PearLauncherLayout"
        property real leftPanelWidth: 328
        property real rightPanelWidth: 260
        property real recentAppsHeight: 130
        property real bgTransparency: 0.30
        property real bgBlur: 0.25
    }

    property QtObject globalFavorites: rootModel.favoritesModel
    property QtObject systemFavorites: rootModel.systemFavoritesModel
    property var dragSourceItem: null
    property string dragFavoriteId: ""
    property int dragFavIndex: -1

    function beginItemDrag(item, modelData, favIdx) {
        dragSourceItem = item
        dragFavoriteId = (modelData && modelData.favoriteId) ? modelData.favoriteId : ""
        dragFavIndex = favIdx
        var iconStr = (modelData && typeof modelData.decoration === "string") ? modelData.decoration : ""
        if (modelData && ("pluginName" in modelData) && modelData.pluginName) {
            launcherDragHelper.startDrag(item, modelData.url, iconStr,
                "text/x-plasmoidservicename", modelData.pluginName)
        } else if (modelData && modelData.url) {
            launcherDragHelper.startDrag(item, modelData.url, iconStr)
        }
    }

    function clearDragState() {
        dragSourceItem = null
        dragFavoriteId = ""
        dragFavIndex = -1
    }

    // ── Kicker models ────────────────────────────────────────────────────────
    Kicker.RootModel {
        id: rootModel
        appletInterface: launcherIntegration.tasksRoot
        autoPopulate: false
        flat: true
        sorted: true
        showAllApps: true
        showRecentApps: true
        showRecentDocs: true

        Component.onCompleted: {
            if (favoritesModel && favoritesModel.initForClient) {
                favoritesModel.initForClient("org.kde.plasma.kicker.favorites.instance-" + Plasmoid.id)
            }
            if (systemFavoritesModel) {
                systemFavoritesModel.favorites = ["suspend", "reboot", "shutdown", "lock-screen", "logout"]
            }
        }
    }

    Kicker.RunnerModel {
        id: runnerModel
        favoritesModel: launcherIntegration.globalFavorites
        appletInterface: launcherIntegration.tasksRoot
        mergeResults: true
    }

    Kicker.DragHelper {
        id: launcherDragHelper
        dragIconSize: Math.round(Kirigami.Units.iconSizes.medium * 1.5)
    }

    // ── SVG helpers — invisible measurement items ─────────────────────────────
    KSvg.FrameSvgItem {
        id: highlightItemSvg
        imagePath: "widgets/viewitem"
        prefix: "hover"
        visible: false; width: 0; height: 0
    }
    KSvg.FrameSvgItem {
        id: panelSvg
        imagePath: "widgets/panel-background"
        visible: false; width: 0; height: 0
    }
    KSvg.FrameSvgItem {
        id: dialogSvg
        imagePath: "dialogs/background"
        visible: false; width: 0; height: 0
    }

    // ── Zoom ──────────────────────────────────────────────────────────────────
    readonly property real _baseSize: Plasmoid.configuration.iconSize
    readonly property real zoomFactor: DockZoom.calculateZoomFactor(
        dockRef, Plasmoid.configuration.iconSize, Plasmoid.configuration.amplitud,
        Plasmoid.configuration.magnification, tasksRoot.vertical, dockIndex, entryProgress
    )

    property real entryProgress: (dockRef && dockRef.insideDock) ? 1.0 : 0.0
    Behavior on entryProgress {
        NumberAnimation { duration: 200; easing.type: Easing.OutCubic }
    }

    // ── Size & position ───────────────────────────────────────────────────────
    clip: false
    width:  tasksRoot.vertical ? _baseSize : (_baseSize * zoomFactor)
    height: tasksRoot.vertical ? (_baseSize * zoomFactor) : tasksRoot.height

    readonly property bool inPanel: (Plasmoid.location === PlasmaCore.Types.TopEdge
        || Plasmoid.location === PlasmaCore.Types.RightEdge
        || Plasmoid.location === PlasmaCore.Types.BottomEdge
        || Plasmoid.location === PlasmaCore.Types.LeftEdge)

    x: {
        if (tasksRoot.vertical && tasksRoot.isLeftPanel) return 0
        if (tasksRoot.vertical) return (parent.width / 2) - (dockRef.spacing * 3)
        return itemPos
    }
    y: {
        if (tasksRoot.isTopPanel) return 0
        if (tasksRoot.vertical) return itemPos
        return 0
    }

    property real itemPos: {
        let pos = dockRef ? dockRef.centerOffset : 0
        let finder = dockRef ? dockRef.pearFinderItem : null
        if (finder && finder.width > 0) {
            pos += (tasksRoot.vertical ? finder.height : finder.width) + (dockRef ? dockRef.spacing : 0)
        }
        return pos
    }

    // ── Task indicator — intentionally hidden for launcher (not a running window) ──
    KSvg.FrameSvgItem {
        id: indicatorFrame
        visible: false
    }

    // ── Icon ──────────────────────────────────────────────────────────────────
    Item {
        id: iconBox
        width: _baseSize
        height: _baseSize
        anchors.centerIn: tasksRoot.vertical ? parent : undefined
        anchors.bottom: parent.bottom
        anchors.bottomMargin: 0
        anchors.horizontalCenter: !tasksRoot.vertical ? parent.horizontalCenter : undefined

        property int baseRenderSize: _baseSize * 2
        scale: zoomFactor
        transformOrigin: {
            switch (Plasmoid.location) {
            case PlasmaCore.Types.BottomEdge: return Item.Bottom
            case PlasmaCore.Types.TopEdge:    return Item.Top
            case PlasmaCore.Types.LeftEdge:   return Item.Left
            case PlasmaCore.Types.RightEdge:  return Item.Right
            default:                          return Item.Bottom
            }
        }

        Kirigami.Icon {
            id: dockIcon
            width: iconBox.baseRenderSize
            height: iconBox.baseRenderSize
            source: Qt.resolvedUrl("icons/appicons/launchpad_light.png")
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: tasksRoot.isTopPanel ? 0 : Kirigami.Units.smallSpacing
            transformOrigin: Item.Bottom
            scale: 1 / (iconBox.baseRenderSize / iconBox.width)
            smooth: true
            antialiasing: true
        }

        Item {
            id: reflectionContainer
            visible: Plasmoid.configuration.showReflection
            opacity: 0.4
            clip: true
            z: -5
            width:  tasksRoot.vertical ? iconBox.width / 2 : iconBox.width
            height: tasksRoot.vertical ? iconBox.height   : iconBox.height / 2
            x: {
                switch (Plasmoid.location) {
                case PlasmaCore.Types.LeftEdge:  return -width - Kirigami.Units.smallSpacing * 2.5
                case PlasmaCore.Types.RightEdge: return iconBox.width + Kirigami.Units.smallSpacing * 2.5
                default: return 0
                }
            }
            y: {
                switch (Plasmoid.location) {
                case PlasmaCore.Types.TopEdge:    return -height - Kirigami.Units.smallSpacing * 2
                case PlasmaCore.Types.BottomEdge: return iconBox.height + Kirigami.Units.smallSpacing * 2
                default: return 0
                }
            }
            Kirigami.Icon {
                width: dockIcon.width; height: dockIcon.height
                source: dockIcon.source
                smooth: true; antialiasing: true
                anchors.centerIn: parent
                scale: dockIcon.scale
                transform: Scale {
                    origin.x: width / 2; origin.y: height / 2
                    xScale: tasksRoot.vertical ? -1 : 1
                    yScale: tasksRoot.vertical ? 1 : -1
                }
            }
        }
    }

    // ── Mouse / tooltip ───────────────────────────────────────────────────────
    MouseArea {
        anchors.fill: parent
        activeFocusOnTab: true
        hoverEnabled: true
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: function(mouse) {
            if (mouse.button === Qt.LeftButton) launcherDialog.toggle()
        }
    }

    PlasmaCore.ToolTipArea {
        anchors.fill: parent
        mainText: launcherIntegration.title
    }

    // open the popup in search-only mode (keyboard shortcut) — centered on screen
    function openSearch() {
        if (launcherDialog.visible && !launcherDialog.searchOnlyMode) {
            launcherDialog.closeAnimated()
        }
        launcherDialog.searchOnlyMode = true
        launcherDialog.visible = true
        Qt.callLater(function() { searchTextField.forceActiveFocus() })
    }

    // toggle the full app launcher popup (Applications grid + search bar)
    function toggleLauncher() {
        if (launcherDialog.visible && launcherDialog.searchOnlyMode) {
            launcherDialog.searchOnlyMode = false
            Qt.callLater(function() { searchTextField.forceActiveFocus() })
        } else {
            launcherDialog.toggle()
        }
    }

    // ==========================================================================
    //  BACKGROUND CAPTURE FOR REAL-TIME GPU BLUR (FastBlur 0%..100%)
    // ==========================================================================
    Plasma5Support.DataSource {
        id: bgCaptureRunner
        engine: "executable"
        connectedSources: []
        onNewData: function(sourceName, data) {
            disconnectSource(sourceName)
            launcherDialog.finishBgCapture()
        }
    }

    Timer {
        id: bgCaptureFallbackTimer
        interval: 800
        repeat: false
        onTriggered: launcherDialog.finishBgCapture()
    }

    // ==========================================================================
    //  POPUP  (MenuRepresentation + MainView + all sub-views inlined)
    // ==========================================================================
    PlasmaCore.Dialog {
        id: launcherDialog

        objectName: "launcherPopup"
        flags: Qt.WindowStaysOnTopHint | Qt.FramelessWindowHint
        location: launcherDialog.searchOnlyMode ? PlasmaCore.Types.Floating : PlasmaCore.Types.FullScreen
        hideOnWindowDeactivate: !launcherDragHelper.dragging
        backgroundHints: PlasmaCore.Dialog.NoBackground
        color: "transparent"

        readonly property rect screenGeom: Plasmoid.containment ? Plasmoid.containment.screenGeometry : Qt.rect(0, 0, Screen.width, Screen.height)

        property int    bgCaptureSlot: 0
        property string pendingCapturePath: ""
        property string bgCaptureUrl: ""
        property bool   pendingOpenAfterCapture: false

        function startBgCaptureAndOpen() {
            if (pendingOpenAfterCapture) return
            pendingOpenAfterCapture = true
            var nextSlot = (bgCaptureSlot + 1) % 2
            pendingCapturePath = "/tmp/pearlauncher_bg_" + nextSlot + ".jpg"
            bgCaptureSlot = nextSlot
            bgCaptureFallbackTimer.restart()
            bgCaptureRunner.connectSource("spectacle -b -n -f -o " + pendingCapturePath)
        }

        function finishBgCapture() {
            if (!pendingOpenAfterCapture) return
            pendingOpenAfterCapture = false
            bgCaptureFallbackTimer.stop()
            if (pendingCapturePath !== "") {
                bgCaptureUrl = "file://" + pendingCapturePath
            }
            searchOnlyMode = false
            visible = true
        }

        function updateGlassBlur() {
            var rootObj = launcherIntegration.tasksRoot
            var b = rootObj ? rootObj.backend : null
            if (!b) return
            if (!launcherDialog.visible || launcherDialog.isClosing || !launcherDialog.searchOnlyMode) {
                b.setBlurBehind(launcherDialog, false, 0, 0, 0, 0, 0)
                if (launcherDialog.requestUpdate) launcherDialog.requestUpdate()
                return
            }
            var sp = rootObj.skinParams || ({})
            var radius = sp.blurRadius || 24
            b.setBlurBehind(
                launcherDialog,
                true,
                0,
                0,
                launcherFs.width,
                launcherFs.height,
                radius
            )
            if (launcherDialog.requestUpdate) {
                launcherDialog.requestUpdate()
            }
        }

        property bool isClosing: false
        property bool searchOnlyMode: false   // true = search-only, centered; false = full screen app launcher
        property int  iconSize:     Math.round(Kirigami.Units.iconSizes.large * 1.5)
        property int  listIconSize: Math.round(Kirigami.Units.iconSizes.medium * 1.5)
        property int  columns:      appsGrid ? Math.max(1, Math.floor(appsGrid.width / cellSizeWidth)) : 7

        property int cellSizeHeight: iconSize
            + Kirigami.Units.gridUnit * 2
            + 2 * Math.max(
                highlightItemSvg.margins.top  + highlightItemSvg.margins.bottom,
                highlightItemSvg.margins.left + highlightItemSvg.margins.right)
        property int cellSizeWidth: cellSizeHeight

        onIsClosingChanged: {
            if (isClosing) {
                Qt.callLater(updateGlassBlur)
            }
        }

        onVisibleChanged: {
            if (!visible) {
                isClosing = false
                searchOnlyMode = false
                launcherDialog.reset()
                Qt.callLater(updateGlassBlur)
            } else {
                isClosing = false
                var p0 = popupPosition(launcherFs.width, launcherFs.height)
                launcherDialog.x = p0.x
                launcherDialog.y = p0.y
                Qt.callLater(function() {
                    var p = popupPosition(launcherFs.width, launcherFs.height)
                    launcherDialog.x = p.x
                    launcherDialog.y = p.y
                    launcherMain.currentDateString = Qt.formatDate(new Date(), "dddd, MMMM d, yyyy")
                    launcherDialog.requestActivate()
                    searchTextField.forceActiveFocus()
                    updateGlassBlur()
                })
            }
        }

        onHeightChanged: {
            if (visible) {
                var p = popupPosition(launcherFs.width, launcherFs.height)
                launcherDialog.x = p.x
                launcherDialog.y = p.y
                Qt.callLater(updateGlassBlur)
            }
        }

        onWidthChanged: {
            if (visible) {
                Qt.callLater(updateGlassBlur)
            }
        }

        function toggle() {
            if (visible) closeAnimated()
            else {
                searchOnlyMode = false
                if (launcherLayoutSettings.bgBlur > 0.005) {
                    startBgCaptureAndOpen()
                } else {
                    visible = true
                }
            }
        }
        function closeAnimated() {
            if (visible && !isClosing) isClosing = true
        }
        function reset() {
            if (launcherMain) launcherMain.reset()
        }
        function popupPosition(w, h) {
            var screen = launcherDialog.screenGeom
            if (!launcherDialog.searchOnlyMode) {
                return Qt.point(screen.x, screen.y)
            }
            var px = screen.x + (screen.width  - w) / 2
            var py = screen.y + (screen.height - h) / 2
            return Qt.point(px, py)
        }

        // ── FocusScope set via mainItem so PlasmaCore.Dialog registers content ─
        mainItem: FocusScope {
            id: launcherFs
            focus: true

            property real innerPadding: launcherDialog.searchOnlyMode ? 15 : 40

            width: launcherDialog.searchOnlyMode
                ? 600
                : Math.max(600, launcherDialog.screenGeom.width - launcherDialog.margins.left - launcherDialog.margins.right)
            height: launcherDialog.searchOnlyMode
                ? (launcherMain.searching ? 600 : 60)
                : Math.max(400, launcherDialog.screenGeom.height - launcherDialog.margins.top - launcherDialog.margins.bottom)
            clip: true

            onWidthChanged: Qt.callLater(launcherDialog.updateGlassBlur)
            onHeightChanged: Qt.callLater(launcherDialog.updateGlassBlur)

            // ── Dock-matching Glass Background (active PearDock skin + Liquid Gel prism shader) ──
            Item {
                id: glassBgContainer
                anchors.fill: parent
                z: -2
                clip: true

                readonly property var sp: (launcherIntegration.tasksRoot && launcherIntegration.tasksRoot.skinParams)
                    ? launcherIntegration.tasksRoot.skinParams : ({})
                readonly property real bgOpacity: Math.max(0.0, Math.min(1.0, 1.0 - launcherLayoutSettings.bgTransparency))

                // Captured desktop/windows underneath the launcher for real-time GPU blur
                Image {
                    id: bgCaptureImg
                    anchors.fill: parent
                    source: launcherDialog.bgCaptureUrl
                    fillMode: Image.PreserveAspectCrop
                    cache: false
                    asynchronous: false
                    visible: false
                }

                FastBlur {
                    id: bgBlurEffect
                    anchors.fill: parent
                    source: bgCaptureImg
                    radius: Math.round(launcherLayoutSettings.bgBlur * 96)
                    transparentBorder: false
                    visible: !launcherDialog.searchOnlyMode
                        && launcherLayoutSettings.bgBlur > 0.005
                        && bgCaptureImg.status === Image.Ready
                }

                layer.enabled: sp.liquidGelEffect === true
                layer.effect: ShaderEffect {
                    property real cornerRadius:       launcherDialog.searchOnlyMode ? (glassBgContainer.sp.blurRadius || 24) : 0
                    property real edgeSize:           (glassBgContainer.sp.blurRadius || 24) * 1.5
                    property real refractionStrength: glassBgContainer.sp.refractionStrength || 8.0
                    property real rgbFringing:        glassBgContainer.sp.rgbFringing || 2.0
                    property real itemWidth:          width
                    property real itemHeight:         height
                    vertexShader:   Qt.resolvedUrl("../shaders/dock_prism.vert.qsb")
                    fragmentShader: Qt.resolvedUrl("../shaders/dock_prism.frag.qsb")
                }

                BorderImage {
                    id: launcherSkinBg
                    anchors.fill: parent
                    anchors.margins: launcherDialog.searchOnlyMode ? 0 : -24
                    opacity: glassBgContainer.bgOpacity
                    cache: true
                    smooth: true
                    asynchronous: true
                    source: glassBgContainer.sp.imageBottom || ""
                    visible: source.toString() !== ""
                    horizontalTileMode: BorderImage.Stretch
                    verticalTileMode: BorderImage.Stretch
                    border {
                        left:   glassBgContainer.sp.left   || 20
                        top:    glassBgContainer.sp.top    || 20
                        right:  glassBgContainer.sp.right  || 20
                        bottom: glassBgContainer.sp.bottom || 20
                    }
                }

                // Fallback frosted glass tint if no dock skin image is loaded
                Rectangle {
                    anchors.fill: parent
                    visible: !launcherSkinBg.visible
                    radius: launcherDialog.searchOnlyMode ? (glassBgContainer.sp.blurRadius || 24) : 0
                    color: Qt.rgba(0.08, 0.09, 0.12, glassBgContainer.bgOpacity)
                }

                // Adjustable dark glass tint controlled by Transparency slider (default 30% transparency = 70% dark tint)
                Rectangle {
                    anchors.fill: parent
                    radius: launcherDialog.searchOnlyMode ? (glassBgContainer.sp.blurRadius || 24) : 0
                    color: Qt.rgba(0, 0, 0, glassBgContainer.bgOpacity)
                }
            }

            MouseArea {
                anchors.fill: parent
                z: -1
                onClicked: launcherDialog.closeAnimated()
            }

            opacity: launcherDialog.isClosing ? 0.0 : 1.0
            Behavior on opacity {
                NumberAnimation {
                    duration: 200
                    easing.type: Easing.OutCubic
                    onRunningChanged: {
                        if (!running && launcherDialog.isClosing) {
                            launcherDialog.visible = false
                            launcherDialog.isClosing = false
                        }
                    }
                }
            }

            Keys.onPressed: event => {
                if (event.key === Qt.Key_Escape) launcherDialog.closeAnimated()
            }

            Item {
                id: svgOffsetItem
                x: 0
                y: 0
                width:  parent.width
                height: parent.height

                // ── MainView ─────────────────────────────────────────────────
                Item {
                    id: launcherMain

                    x: launcherFs.innerPadding
                    y: launcherDialog.searchOnlyMode ? 0 : launcherFs.innerPadding
                    width:  svgOffsetItem.width  - launcherFs.innerPadding
                    height: launcherDialog.searchOnlyMode
                        ? svgOffsetItem.height
                        : svgOffsetItem.height - launcherFs.innerPadding * 2

                    property bool searching: searchTextField.text !== ""
                    property string currentDateString: Qt.formatDate(new Date(), "dddd, MMMM d, yyyy")

                    Timer {
                        interval: 30000
                        running: launcherDialog.visible
                        repeat: true
                        onTriggered: launcherMain.currentDateString = Qt.formatDate(new Date(), "dddd, MMMM d, yyyy")
                    }

                    readonly property color textColor:      "#ffffff"
                    readonly property string textFont:      Kirigami.Theme.defaultFont
                    readonly property real   textSize:      10
                    readonly property color  bgColor:       Kirigami.Theme.backgroundColor
                    readonly property color  highlightColor:Kirigami.Theme.highlightColor

                    property bool isDarkTheme: true
                    property color contrastBgColor: Qt.rgba(1, 1, 1, 0.18)
                    property color dimmedTextColor: Qt.rgba(1, 1, 1, 0.75)

                    property bool showAllApps: true

                    function reload() { searchTextField.clear(); launcherAppList.reset() }
                    function reset()  { searchTextField.clear(); launcherAppList.reset() }

                    Item {
                        id: panelsContainer
                        anchors.fill: parent

                        readonly property real usableWidth: Math.max(400, width - launcherFs.innerPadding)
                        readonly property real effectiveRightWidth: launcherDialog.searchOnlyMode
                            ? width
                            : Math.max(100, Math.min(launcherLayoutSettings.rightPanelWidth, Math.max(100, usableWidth - 280)))
                        readonly property real effectiveLeftWidth: Math.max(80, Math.min(launcherLayoutSettings.leftPanelWidth, Math.max(80, usableWidth - effectiveRightWidth - 220)))

                        // ── Favorites Sidebar (resizable multi-column icon grid + horizontal power row) ──
                        ColumnLayout {
                            id: favoritesSidebar
                            visible: !launcherDialog.searchOnlyMode
                            anchors.left: parent.left
                            anchors.top: parent.top
                            anchors.bottom: parent.bottom
                            width: panelsContainer.effectiveLeftWidth
                            clip: true
                            spacing: 10

                            Keys.priority: Keys.AfterItem
                            Keys.forwardTo: [searchTextField]

                            Item {
                                Layout.fillWidth: true
                                Layout.preferredHeight: 54

                                Kirigami.Icon {
                                    anchors.centerIn: parent
                                    source: "favorite-symbolic"
                                    isMask: true
                                    color: launcherMain.dimmedTextColor
                                    width: 26
                                    height: 26
                                }
                            }

                            Rectangle {
                                Layout.fillWidth: true
                                height: 1.5
                                color: launcherMain.contrastBgColor
                            }

                            GridView {
                                id: sideFavoritesList
                                Layout.fillWidth: true
                                Layout.fillHeight: true
                                clip: true
                                cellWidth: 82
                                cellHeight: 82
                                leftMargin: Math.max(0, Math.floor((width - Math.max(1, Math.floor(width / cellWidth)) * cellWidth) / 2))
                                boundsBehavior: Flickable.StopAtBounds
                                model: launcherIntegration.globalFavorites
                                readonly property int favCols: Math.max(1, Math.floor(width / cellWidth))

                                Rectangle {
                                    anchors.fill: parent
                                    radius: 12
                                    z: -2
                                    visible: favDropArea.containsDrag
                                    color: Qt.rgba(launcherMain.highlightColor.r, launcherMain.highlightColor.g, launcherMain.highlightColor.b, 0.16)
                                    border.width: 2
                                    border.color: launcherMain.highlightColor
                                }

                                Rectangle {
                                    id: favDropIndicator
                                    visible: favDropArea.containsDrag && favDropArea.dropIndex >= 0
                                    z: 20
                                    width: 4
                                    height: sideFavoritesList.cellHeight - 16
                                    radius: 2
                                    color: launcherMain.highlightColor
                                    x: {
                                        var idx = Math.min(favDropArea.dropIndex, sideFavoritesList.count)
                                        var col = idx % sideFavoritesList.favCols
                                        return col * sideFavoritesList.cellWidth + 2
                                    }
                                    y: {
                                        var idx = Math.min(favDropArea.dropIndex, sideFavoritesList.count)
                                        var row = Math.floor(idx / sideFavoritesList.favCols)
                                        return Math.max(4, row * sideFavoritesList.cellHeight - sideFavoritesList.contentY + 8)
                                    }
                                }

                                DropArea {
                                    id: favDropArea
                                    anchors.fill: parent
                                    z: 10
                                    property int dropIndex: -1

                                    function computeDropIndex(px, py) {
                                        var cPos = favDropArea.mapToItem(sideFavoritesList.contentItem, px, py)
                                        var idx = sideFavoritesList.indexAt(cPos.x, cPos.y)
                                        if (idx < 0) {
                                            return cPos.y < 0 ? 0 : sideFavoritesList.count
                                        }
                                        return idx
                                    }

                                    onEntered: drag => {
                                        if (launcherIntegration.dragFavoriteId !== "" || drag.hasUrls) {
                                            dropIndex = computeDropIndex(drag.x, drag.y)
                                            drag.accepted = true
                                        } else {
                                            drag.accepted = false
                                        }
                                    }
                                    onPositionChanged: drag => {
                                        if (launcherIntegration.dragFavoriteId !== "" || drag.hasUrls) {
                                            dropIndex = computeDropIndex(drag.x, drag.y)
                                            drag.accepted = true
                                        }
                                    }
                                    onExited: {
                                        dropIndex = -1
                                    }
                                    onDropped: drop => {
                                        var targetIdx = computeDropIndex(drop.x, drop.y)
                                        var favs = launcherIntegration.globalFavorites
                                        if (favs && favs.enabled) {
                                            if (launcherIntegration.dragFavIndex >= 0) {
                                                var fromIdx = launcherIntegration.dragFavIndex
                                                var toIdx = Math.max(0, Math.min(favs.count - 1, targetIdx))
                                                if (fromIdx !== toIdx) {
                                                    favs.moveRow(fromIdx, toIdx)
                                                }
                                                drop.acceptProposedAction()
                                            } else if (launcherIntegration.dragFavoriteId !== "") {
                                                var favId = launcherIntegration.dragFavoriteId
                                                if (!favs.isFavorite(favId)) {
                                                    if (targetIdx >= 0 && targetIdx < favs.count) {
                                                        favs.addFavorite(favId, targetIdx)
                                                    } else {
                                                        favs.addFavorite(favId)
                                                    }
                                                }
                                                drop.acceptProposedAction()
                                            } else if (drop.hasUrls && drop.urls.length > 0) {
                                                favs.addFavorite(drop.urls[0].toString())
                                                drop.acceptProposedAction()
                                            }
                                        }
                                        dropIndex = -1
                                        launcherIntegration.clearDragState()
                                    }
                                }

                                delegate: Item {
                                    id: favSidebarDelegate
                                    required property var model
                                    required property int index

                                    property var triggerModel: sideFavoritesList.model
                                    property bool hasActionList: (
                                        (model.favoriteId !== null) ||
                                        (("hasActionList" in model) && model.hasActionList !== null)
                                    )

                                    width: sideFavoritesList.cellWidth
                                    height: sideFavoritesList.cellHeight

                                    function trigger() {
                                        triggerModel.trigger(index, "", null)
                                        launcherDialog.toggle()
                                    }

                                    Rectangle {
                                        anchors.fill: parent
                                        anchors.margins: 4
                                        radius: 14
                                        color: (favSidebarMouse.containsMouse && !(launcherMain.searching && launcherSearchList.suppressMouseHover)) ? launcherMain.contrastBgColor : "transparent"
                                        Behavior on color { ColorAnimation { duration: 100 } }
                                    }

                                    Kirigami.Icon {
                                        anchors.centerIn: parent
                                        width: 58
                                        height: 58
                                        source: model.decoration
                                    }

                                    ToolTip.visible: favSidebarMouse.containsMouse && !launcherDragHelper.dragging && !(launcherMain.searching && launcherSearchList.suppressMouseHover)
                                    ToolTip.text: ("name" in model ? model.name : model.display)
                                    ToolTip.delay: 300

                                    MouseArea {
                                        id: favSidebarMouse
                                        anchors.fill: parent
                                        hoverEnabled: true
                                        acceptedButtons: Qt.LeftButton | Qt.RightButton
                                        cursorShape: Qt.PointingHandCursor
                                        property int pressX: -1
                                        property int pressY: -1
                                        onPressed: mouse => {
                                            if (mouse.button === Qt.LeftButton) {
                                                pressX = mouse.x
                                                pressY = mouse.y
                                            }
                                        }
                                        onReleased: { pressX = -1; pressY = -1 }
                                        onCanceled: { pressX = -1; pressY = -1 }
                                        onPositionChanged: mouse => {
                                            if (pressed && pressX !== -1 && launcherDragHelper.isDrag(pressX, pressY, mouse.x, mouse.y)) {
                                                pressX = -1
                                                pressY = -1
                                                launcherIntegration.beginItemDrag(favSidebarDelegate, model, index)
                                                return
                                            }
                                            if (launcherMain.searching && launcherSearchList.suppressMouseHover && !searchTypingTimer.running) {
                                                var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                                if (launcherSearchList.lastMouseX < 0) {
                                                    launcherSearchList.lastMouseX = pt.x
                                                    launcherSearchList.lastMouseY = pt.y
                                                } else {
                                                    var dx = pt.x - launcherSearchList.lastMouseX
                                                    var dy = pt.y - launcherSearchList.lastMouseY
                                                    if (dx * dx + dy * dy >= 64) {
                                                        launcherSearchList.suppressMouseHover = false
                                                        launcherSearchList.lastMouseX = pt.x
                                                        launcherSearchList.lastMouseY = pt.y
                                                    }
                                                }
                                            }
                                        }
                                        onClicked: mouse => {
                                            if (mouse.button === Qt.RightButton) {
                                                if (favSidebarDelegate.hasActionList) {
                                                    var al = model.actionList || []
                                                    Tools.fillActionMenu(i18n, favSidebarMenu, al,
                                                        launcherIntegration.globalFavorites, model.favoriteId)
                                                    favSidebarMenu.visualParent = favSidebarDelegate
                                                    favSidebarMenu.open(mouse.x, mouse.y)
                                                }
                                            } else {
                                                favSidebarDelegate.trigger()
                                            }
                                        }
                                    }

                                    Item {
                                        id: favSidebarMenu
                                        property QtObject menu: null
                                        property Item visualParent: favSidebarDelegate
                                        property variant actionList
                                        onActionListChanged: refreshMenu()
                                        function open(x, y) {
                                            if (!menu) return
                                            if (x !== undefined && y !== undefined) menu.open(x, y)
                                            else menu.open()
                                        }
                                        function refreshMenu() {
                                            if (menu) menu.destroy()
                                            if (!actionList) return
                                            menu = favSidebarMenuComp.createObject(favSidebarMenu)
                                            fillMenu(menu, actionList)
                                        }
                                        function fillMenu(m, items) {
                                            if (!items) return
                                            items.forEach(function(ai) {
                                                if (ai.subActions) {
                                                    var sub = favSidebarSubMenuComp.createObject(m, {"actionItem": ai})
                                                    fillMenu(sub.submenu, ai.subActions)
                                                } else {
                                                    favSidebarMenuItemComp.createObject(m, {"actionItem": ai})
                                                }
                                            })
                                        }
                                        Component { id: favSidebarMenuComp; PlasmaExtras.Menu { visualParent: favSidebarMenu.visualParent } }
                                        Component {
                                            id: favSidebarSubMenuComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text: actionItem.text ? actionItem.text : ""
                                                icon: actionItem.icon ? actionItem.icon : null
                                                property PlasmaExtras.Menu submenu: PlasmaExtras.Menu { visualParent: parent.action }
                                            }
                                        }
                                        Component {
                                            id: favSidebarMenuItemComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text:      actionItem.text      ? actionItem.text      : ""
                                                enabled:   actionItem.type !== "title" && ("enabled" in actionItem ? actionItem.enabled : true)
                                                separator: actionItem.type === "separator"
                                                section:   actionItem.type === "title"
                                                icon:      actionItem.icon      ? actionItem.icon      : null
                                                checkable: actionItem.checkable ? actionItem.checkable : false
                                                checked:   actionItem.checked   ? actionItem.checked   : false
                                                onClicked: {
                                                    var close = Tools.triggerAction(
                                                        favSidebarDelegate.triggerModel, favSidebarDelegate.index,
                                                        actionItem.actionId, actionItem.actionArgument)
                                                    if (close) launcherDialog.closeAnimated()
                                                }
                                            }
                                        }
                                    }
                                }

                                PlasmaComponents.Label {
                                    anchors.centerIn: parent
                                    width: parent.width - 8
                                    visible: sideFavoritesList.count === 0
                                    text: i18n("Drag apps here")
                                    color: launcherMain.dimmedTextColor
                                    font.pointSize: 9
                                    wrapMode: Text.WordWrap
                                    horizontalAlignment: Text.AlignHCenter
                                }
                            }

                            Rectangle {
                                Layout.fillWidth: true
                                height: 1.5
                                color: launcherMain.contrastBgColor
                                visible: launcherIntegration.systemFavorites && launcherIntegration.systemFavorites.count > 0
                            }

                            RowLayout {
                                id: sideSystemRow
                                Layout.fillWidth: true
                                spacing: 4
                                visible: launcherIntegration.systemFavorites && launcherIntegration.systemFavorites.count > 0

                                Repeater {
                                    model: launcherIntegration.systemFavorites
                                    delegate: Item {
                                        id: sysActionBtn
                                        required property var model
                                        required property int index
                                        Layout.fillWidth: true
                                        Layout.preferredHeight: 64

                                        Rectangle {
                                            anchors.fill: parent
                                            radius: 14
                                            color: sysActionMouse.containsMouse ? launcherMain.contrastBgColor : "transparent"
                                            Behavior on color { ColorAnimation { duration: 100 } }
                                        }

                                        Kirigami.Icon {
                                            anchors.centerIn: parent
                                            width: Math.min(52, Math.max(22, Math.floor(favoritesSidebar.width / 5) - 10))
                                            height: width
                                            source: model.decoration
                                            isMask: true
                                            color: "#ffffff"
                                        }

                                        ToolTip.visible: sysActionMouse.containsMouse
                                        ToolTip.text: ("name" in model ? model.name : model.display)
                                        ToolTip.delay: 200

                                        MouseArea {
                                            id: sysActionMouse
                                            anchors.fill: parent
                                            hoverEnabled: true
                                            cursorShape: Qt.PointingHandCursor
                                            onClicked: {
                                                launcherIntegration.systemFavorites.trigger(index, "", null)
                                                launcherDialog.toggle()
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        // ── Draggable Vertical Splitter (Left Panel Resize) ───
                        Item {
                            id: leftSplitter
                            visible: !launcherDialog.searchOnlyMode
                            anchors.left: favoritesSidebar.right
                            anchors.top: parent.top
                            anchors.bottom: parent.bottom
                            width: 20

                            Rectangle {
                                anchors.centerIn: parent
                                width: (leftSplitterMouse.containsMouse || leftSplitterMouse.pressed) ? 4 : 1.5
                                height: parent.height
                                radius: width / 2
                                color: leftSplitterMouse.pressed
                                    ? launcherMain.highlightColor
                                    : (leftSplitterMouse.containsMouse ? Qt.rgba(1, 1, 1, 0.7) : launcherMain.contrastBgColor)
                                Behavior on width { NumberAnimation { duration: 100 } }
                                Behavior on color { ColorAnimation { duration: 100 } }
                            }

                            MouseArea {
                                id: leftSplitterMouse
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.SplitHCursor
                                property real dragStartX: 0
                                property real dragStartWidth: 0
                                onPressed: mouse => {
                                    var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                    dragStartX = pt.x
                                    dragStartWidth = panelsContainer.effectiveLeftWidth
                                    mouse.accepted = true
                                }
                                onPositionChanged: mouse => {
                                    if (!pressed) return
                                    var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                    var dx = pt.x - dragStartX
                                    var maxW = Math.max(120, panelsContainer.usableWidth - panelsContainer.effectiveRightWidth - 220)
                                    launcherLayoutSettings.leftPanelWidth = Math.round(Math.max(80, Math.min(maxW, dragStartWidth + dx)))
                                }
                                onDoubleClicked: launcherLayoutSettings.leftPanelWidth = 328
                            }
                        }

                        // ── Center Column (Date + Apps Grid + Recent Apps / Search Results) ──
                        ColumnLayout {
                            id: centerColumn
                            anchors.left: launcherDialog.searchOnlyMode ? parent.left : leftSplitter.right
                            anchors.right: launcherDialog.searchOnlyMode ? parent.right : rightSplitter.left
                            anchors.top: launcherDialog.searchOnlyMode ? rightSidebar.bottom : parent.top
                            anchors.bottom: parent.bottom
                            visible: !launcherDialog.searchOnlyMode || launcherMain.searching
                            clip: true
                            spacing: 0

                            // Big White Date Header
                            Item {
                                id: dateHeader
                                visible: !launcherDialog.searchOnlyMode
                                Layout.fillWidth: true
                                Layout.preferredHeight: 54
                                clip: true

                                Text {
                                    anchors {
                                        left: parent.left
                                        right: parent.right
                                        verticalCenter: parent.verticalCenter
                                        leftMargin: 8
                                        rightMargin: 8
                                    }
                                    text: launcherMain.currentDateString
                                    font.pointSize: 28
                                    font.weight: Font.Bold
                                    color: "#ffffff"
                                    horizontalAlignment: Text.AlignHCenter
                                    elide: Text.ElideRight
                                }
                            }

                            // Separator under Date
                            Rectangle {
                                Layout.fillWidth: true
                                height: 1.5
                                color: launcherMain.contrastBgColor
                                visible: !launcherDialog.searchOnlyMode
                            }

                            // ── AllAppsList (Apps Grid/List + Most Recent Apps bar) ──
                            ColumnLayout {
                                id: launcherAppList
                                Layout.fillHeight: true
                                Layout.fillWidth:  true
                                Layout.topMargin: 12
                                spacing: 0

                                Keys.priority: Keys.AfterItem
                                Keys.forwardTo: [searchTextField]

                                visible: !launcherDialog.searchOnlyMode && opacity > 0
                                opacity: launcherMain.searching ? 0.0 : 1.0
                                Behavior on opacity {
                                    NumberAnimation { duration: 100; easing.type: Easing.OutQuart }
                                }

                                property QtObject allAppsModel:  rootModel.modelForRow(2)
                                property QtObject recentAppsModel: null
                                property QtObject currentModel:  rootModel.modelForRow(2)

                                property var appsCategoriesList: {
                                    var cats = []
                                    for (var i = 2; i < rootModel.count - 2; i++) {
                                        cats.push({
                                            name:       rootModel.data(rootModel.index(i, 0), Qt.DisplayRole),
                                            modelIndex: i,
                                            icon:       rootModel.data(rootModel.index(i, 0), Qt.DecorationRole)
                                        })
                                    }
                                    allAppsModel  = rootModel.modelForRow(2)
                                    currentModel  = rootModel.modelForRow(2)
                                    return cats
                                }

                                function updateShowedModel(idx) { currentModel = rootModel.modelForRow(idx) }
                                function reset() { /* nothing to reset for grid */ }

                                Connections {
                                    target: rootModel
                                    function onRefreshed() {
                                        var r = rootModel.modelForRow(0)
                                        if (r) launcherAppList.recentAppsModel = r
                                    }
                                }
                                Component.onCompleted: {
                                    var r = rootModel.modelForRow(0)
                                    if (r) launcherAppList.recentAppsModel = r
                                }

                            // ── Apps GridView (scrollable, like original AppGridView) ──
                            GridView {
                                id: appsGrid

                                Layout.fillHeight: true
                                Layout.fillWidth:  true

                                visible: launcherMain.showAllApps
                                leftMargin: Math.max(0, Math.floor((width - Math.max(1, Math.floor(width / cellWidth)) * cellWidth) / 2))

                                property bool movedWithKeyboard: false
                                property bool movedWithWheel:    false

                                focus: true
                                clip:  true
                                currentIndex: count > 0 ? 0 : -1
                                interactive: height < contentHeight
                                boundsBehavior: Flickable.StopAtBounds
                                keyNavigationEnabled: false
                                keyNavigationWraps:   false
                                highlightMoveDuration: 0

                                cellWidth:  launcherDialog.cellSizeWidth
                                cellHeight: launcherDialog.cellSizeHeight

                                model: launcherAppList.currentModel

                                Connections {
                                    target: launcherDialog
                                    function onVisibleChanged() {
                                        if (!launcherDialog.visible) {
                                            appsGrid.currentIndex = 0
                                            appsGrid.positionViewAtBeginning()
                                        }
                                    }
                                }

                                delegate: Item {
                                    id: gridDelegate
                                    required property var model
                                    required property int index

                                    property var triggerModel: appsGrid.model
                                    property bool isDraging: false
                                    property bool hasActionList: (
                                        (model.favoriteId !== null) ||
                                        (("hasActionList" in model) && model.hasActionList !== null)
                                    )

                                    width:  launcherDialog.cellSizeWidth
                                    height: launcherDialog.cellSizeHeight

                                    function trigger() {
                                        triggerModel.trigger(index, "", null)
                                        launcherDialog.toggle()
                                    }

                                    Kirigami.Icon {
                                        id: appIcon
                                        y: Kirigami.Units.smallSpacing
                                        anchors.horizontalCenter: parent.horizontalCenter
                                        width:  launcherDialog.iconSize
                                        height: launcherDialog.iconSize
                                        source: model.decoration
                                    }

                                    PlasmaComponents.Label {
                                        text: ("name" in model ? model.name : model.display)
                                        font.family:    launcherMain.textFont
                                        font.pointSize: launcherMain.textSize
                                        font.weight: 650
                                        color: launcherMain.textColor
                                        anchors {
                                            top: appIcon.bottom
                                            left: parent.left; right: parent.right
                                            topMargin:   Kirigami.Units.largeSpacing * 1.2
                                            leftMargin:  Kirigami.Units.smallSpacing
                                            rightMargin: Kirigami.Units.smallSpacing
                                        }
                                        textFormat: Text.PlainText
                                        elide: Text.ElideMiddle
                                        horizontalAlignment: Text.AlignHCenter
                                        maximumLineCount: 2
                                        wrapMode: Text.Wrap
                                    }

                                    DropShadow {
                                        anchors.fill: appIcon
                                        horizontalOffset: 0; verticalOffset: 0
                                        radius: 15.0; samples: 16
                                        color: "#33000000"
                                        source: appIcon
                                    }

                                    MouseArea {
                                        anchors.fill: parent
                                        z: parent.z + 1
                                        acceptedButtons: Qt.LeftButton | Qt.RightButton
                                        cursorShape: Qt.PointingHandCursor
                                        hoverEnabled: !appsGrid.movedWithWheel && !launcherMain.searching
                                        property int pressX: -1
                                        property int pressY: -1
                                        onPressed: mouse => {
                                            if (mouse.button === Qt.LeftButton) {
                                                pressX = mouse.x
                                                pressY = mouse.y
                                            }
                                        }
                                        onReleased: { pressX = -1; pressY = -1; isDraging = false }
                                        onCanceled: { pressX = -1; pressY = -1; isDraging = false }
                                        onClicked: mouse => {
                                            if (mouse.button === Qt.RightButton) {
                                                if (gridDelegate.hasActionList) {
                                                    var al = model.actionList || []
                                                    Tools.fillActionMenu(i18n, gridActionMenu, al,
                                                        launcherIntegration.globalFavorites, model.favoriteId)
                                                    gridActionMenu.visualParent = gridDelegate
                                                    gridActionMenu.open(mouse.x, mouse.y)
                                                }
                                            } else {
                                                gridDelegate.trigger()
                                            }
                                        }
                                        onEntered: {
                                            if (!appsGrid.activeFocus) appsGrid.forceActiveFocus(Qt.MouseFocusReason)
                                            appsGrid.currentIndex = index
                                        }
                                        onPositionChanged: mouse => {
                                            if (pressed && pressX !== -1 && launcherDragHelper.isDrag(pressX, pressY, mouse.x, mouse.y)) {
                                                isDraging = true
                                                pressX = -1
                                                pressY = -1
                                                launcherIntegration.beginItemDrag(gridDelegate, model, -1)
                                            }
                                        }
                                    }

                                    Item {
                                        id: gridActionMenu
                                        property QtObject menu: null
                                        property Item visualParent: gridDelegate
                                        property variant actionList
                                        onActionListChanged: refreshMenu()
                                        function open(x, y) {
                                            if (!menu) return
                                            if (x !== undefined && y !== undefined) menu.open(x, y)
                                            else menu.open()
                                        }
                                        function refreshMenu() {
                                            if (menu) menu.destroy()
                                            if (!actionList) return
                                            menu = gridMenuComp.createObject(gridActionMenu)
                                            fillMenu(menu, actionList)
                                        }
                                        function fillMenu(m, items) {
                                            if (!items) return
                                            items.forEach(function(ai) {
                                                if (ai.subActions) {
                                                    var sub = gridSubMenuComp.createObject(m, {"actionItem": ai})
                                                    fillMenu(sub.submenu, ai.subActions)
                                                } else {
                                                    gridMenuItemComp.createObject(m, {"actionItem": ai})
                                                }
                                            })
                                        }
                                        Component { id: gridMenuComp; PlasmaExtras.Menu { visualParent: gridActionMenu.visualParent } }
                                        Component {
                                            id: gridSubMenuComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text: actionItem.text ? actionItem.text : ""
                                                icon: actionItem.icon ? actionItem.icon : null
                                                property PlasmaExtras.Menu submenu: PlasmaExtras.Menu { visualParent: parent.action }
                                            }
                                        }
                                        Component {
                                            id: gridMenuItemComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text:      actionItem.text      ? actionItem.text      : ""
                                                enabled:   actionItem.type !== "title" && ("enabled" in actionItem ? actionItem.enabled : true)
                                                separator: actionItem.type === "separator"
                                                section:   actionItem.type === "title"
                                                icon:      actionItem.icon      ? actionItem.icon      : null
                                                checkable: actionItem.checkable ? actionItem.checkable : false
                                                checked:   actionItem.checked   ? actionItem.checked   : false
                                                onClicked: {
                                                    var close = Tools.triggerAction(
                                                        gridDelegate.triggerModel, gridDelegate.index,
                                                        actionItem.actionId, actionItem.actionArgument)
                                                    if (close) launcherDialog.closeAnimated()
                                                }
                                            }
                                        }
                                    }
                                }

                                Keys.onPressed: event => {
                                    const cols = launcherDialog.columns
                                    const atLeft   = currentIndex % cols === 0
                                    const atTop    = currentIndex < cols
                                    const atRight  = currentIndex % cols === cols - 1
                                    const atBottom = currentIndex >= count - cols
                                    if (count > 1) {
                                        switch (event.key) {
                                        case Qt.Key_Left:  if (!atLeft  && !searchTextField.activeFocus) { moveCurrentIndexLeft();  event.accepted = true } break
                                        case Qt.Key_Right: if (!atRight && !searchTextField.activeFocus) { moveCurrentIndexRight(); event.accepted = true } break
                                        case Qt.Key_Up:    if (!atTop)    { moveCurrentIndexUp();   event.accepted = true } break
                                        case Qt.Key_Down:  if (!atBottom) { moveCurrentIndexDown(); event.accepted = true } break
                                        case Qt.Key_Return:
                                        case Qt.Key_Enter: if (currentItem) { currentItem.trigger(); event.accepted = true } break
                                        }
                                    }
                                    if (event.accepted) { appsGrid.movedWithKeyboard = true; gridKbTimer.restart() }
                                }
                                Timer { id: gridKbTimer; interval: 200; onTriggered: appsGrid.movedWithKeyboard = false }

                                Kirigami.WheelHandler {
                                    target: appsGrid
                                    filterMouseEvents: true
                                    verticalStepSize: 20 * Qt.styleHints.wheelScrollLines
                                    onWheel: { appsGrid.movedWithWheel = true; gridWheelTimer.restart() }
                                }
                                Timer { id: gridWheelTimer; interval: 200; onTriggered: appsGrid.movedWithWheel = false }

                                ScrollBar.vertical: ScrollBar {
                                    id: gridScrollBar
                                    z: 2; parent: appsGrid
                                    height: appsGrid.height
                                    anchors.right: appsGrid.right
                                    active: appsGrid.movedWithWheel
                                    contentItem: Rectangle {
                                        implicitWidth: 10; implicitHeight: 100
                                        radius: width / 2
                                        color: launcherMain.dimmedTextColor
                                        opacity: (gridScrollBar.active && gridScrollBar.size < 1.0) ? 0.75 : 0
                                        Behavior on opacity { NumberAnimation {} }
                                    }
                                    background: Rectangle {
                                        color: gridScrollBar.active ? launcherMain.contrastBgColor : "transparent"
                                        radius: width / 2
                                        opacity: (gridScrollBar.active && gridScrollBar.size < 1.0) ? 1 : 0
                                        Behavior on opacity { NumberAnimation {} }
                                    }
                                }
                            }
                            // end appsGrid

                            // ── Favorites ListView (when !showAllApps, like original AppListView) ──
                            ListView {
                                id: favsList

                                Layout.fillHeight: true
                                Layout.fillWidth:  true
                                Layout.rightMargin: launcherFs.innerPadding

                                visible: !launcherMain.showAllApps

                                property real availableWidth: width
                                property bool movedWithWheel: false
                                property bool movedWithKeyboard: false

                                focus: true
                                clip:  true
                                currentIndex: count > 0 ? 0 : -1
                                interactive: height < contentHeight
                                boundsBehavior: Flickable.StopAtBounds
                                keyNavigationEnabled: false
                                keyNavigationWraps:   false
                                highlightResizeDuration: 0
                                highlightMoveDuration:   50

                                model: launcherAppList.currentModel

                                highlight: Rectangle {
                                    width: favsList.availableWidth
                                    radius: 10; z: -1
                                    color: launcherMain.contrastBgColor
                                }

                                Connections {
                                    target: launcherDialog
                                    function onVisibleChanged() {
                                        if (!launcherDialog.visible) {
                                            favsList.currentIndex = 0
                                            favsList.positionViewAtBeginning()
                                        }
                                    }
                                }

                                delegate: Item {
                                    id: listDelegate
                                    required property var model
                                    required property int index

                                    property var triggerModel: favsList.model
                                    property bool isDraging: false
                                    property bool hasActionList: (
                                        (model.favoriteId !== null) ||
                                        (("hasActionList" in model) && model.hasActionList !== null)
                                    )

                                    width:  favsList.availableWidth
                                    height: launcherDialog.listIconSize + Kirigami.Units.largeSpacing * 2

                                    function trigger() {
                                        triggerModel.trigger(index, "", null)
                                        launcherDialog.toggle()
                                    }
                                    function openActionMenu(x, y) {
                                        var al = model.actionList || []
                                        Tools.fillActionMenu(i18n, listActionMenu, al,
                                            launcherIntegration.globalFavorites, model.favoriteId)
                                        listActionMenu.visualParent = listDelegate
                                        listActionMenu.open(x, y)
                                    }

                                    RowLayout {
                                        anchors { fill: parent; leftMargin: 8; rightMargin: 8 }
                                        spacing: 12
                                        Kirigami.Icon {
                                            implicitWidth:  launcherDialog.listIconSize
                                            implicitHeight: launcherDialog.listIconSize
                                            Layout.alignment: Qt.AlignVCenter
                                            source: model.decoration
                                        }
                                        PlasmaComponents.Label {
                                            Layout.fillWidth: true
                                            text: ("name" in model ? model.name : model.display)
                                            color: launcherMain.textColor
                                            elide: Text.ElideRight
                                            verticalAlignment: Text.AlignVCenter
                                        }
                                    }

                                    MouseArea {
                                        anchors.fill: parent
                                        z: parent.z + 1
                                        acceptedButtons: Qt.LeftButton | Qt.RightButton
                                        cursorShape: Qt.PointingHandCursor
                                        hoverEnabled: !favsList.movedWithWheel && !launcherMain.searching
                                        property int pressX: -1
                                        property int pressY: -1
                                        onPressed: mouse => {
                                            if (mouse.button === Qt.LeftButton) {
                                                pressX = mouse.x
                                                pressY = mouse.y
                                            }
                                        }
                                        onReleased: { pressX = -1; pressY = -1; isDraging = false }
                                        onCanceled: { pressX = -1; pressY = -1; isDraging = false }
                                        onClicked: mouse => {
                                            if (mouse.button === Qt.RightButton) {
                                                if (listDelegate.hasActionList) openActionMenu(mouse.x, mouse.y)
                                            } else {
                                                listDelegate.trigger()
                                            }
                                        }
                                        onEntered: {
                                            if (!favsList.activeFocus) favsList.forceActiveFocus(Qt.MouseFocusReason)
                                            favsList.currentIndex = index
                                        }
                                        onPositionChanged: mouse => {
                                            if (pressed && pressX !== -1 && launcherDragHelper.isDrag(pressX, pressY, mouse.x, mouse.y)) {
                                                isDraging = true
                                                pressX = -1
                                                pressY = -1
                                                launcherIntegration.beginItemDrag(listDelegate, model, -1)
                                            }
                                        }
                                    }

                                    Item {
                                        id: listActionMenu
                                        property QtObject menu: null
                                        property Item visualParent: listDelegate
                                        property variant actionList
                                        onActionListChanged: refreshMenu()
                                        function open(x, y) {
                                            if (!menu) return
                                            if (x !== undefined && y !== undefined) menu.open(x, y)
                                            else menu.open()
                                        }
                                        function refreshMenu() {
                                            if (menu) menu.destroy()
                                            if (!actionList) return
                                            menu = listMenuComp.createObject(listActionMenu)
                                            fillMenu(menu, actionList)
                                        }
                                        function fillMenu(m, items) {
                                            if (!items) return
                                            items.forEach(function(ai) {
                                                if (ai.subActions) {
                                                    var sub = listSubMenuComp.createObject(m, {"actionItem": ai})
                                                    fillMenu(sub.submenu, ai.subActions)
                                                } else {
                                                    listMenuItemComp.createObject(m, {"actionItem": ai})
                                                }
                                            })
                                        }
                                        Component { id: listMenuComp; PlasmaExtras.Menu { visualParent: listActionMenu.visualParent } }
                                        Component {
                                            id: listSubMenuComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text: actionItem.text ? actionItem.text : ""
                                                icon: actionItem.icon ? actionItem.icon : null
                                                property PlasmaExtras.Menu submenu: PlasmaExtras.Menu { visualParent: parent.action }
                                            }
                                        }
                                        Component {
                                            id: listMenuItemComp
                                            PlasmaExtras.MenuItem {
                                                property variant actionItem
                                                text:      actionItem.text      ? actionItem.text      : ""
                                                enabled:   actionItem.type !== "title" && ("enabled" in actionItem ? actionItem.enabled : true)
                                                separator: actionItem.type === "separator"
                                                section:   actionItem.type === "title"
                                                icon:      actionItem.icon      ? actionItem.icon      : null
                                                checkable: actionItem.checkable ? actionItem.checkable : false
                                                checked:   actionItem.checked   ? actionItem.checked   : false
                                                onClicked: {
                                                    var close = Tools.triggerAction(
                                                        listDelegate.triggerModel, listDelegate.index,
                                                        actionItem.actionId, actionItem.actionArgument)
                                                    if (close) launcherDialog.closeAnimated()
                                                }
                                            }
                                        }
                                    }
                                }

                                Keys.onPressed: event => {
                                    if (count >= 1) {
                                        switch (event.key) {
                                        case Qt.Key_Up:
                                            if (currentIndex > 0) { decrementCurrentIndex(); event.accepted = true } break
                                        case Qt.Key_Down:
                                            if (currentIndex < count - 1) { incrementCurrentIndex(); event.accepted = true } break
                                        case Qt.Key_Return:
                                        case Qt.Key_Enter:
                                            if (currentItem) { currentItem.trigger(); event.accepted = true } break
                                        }
                                    }
                                    if (event.accepted) { favsList.movedWithKeyboard = true; favsKbTimer.restart() }
                                }
                                Timer { id: favsKbTimer; interval: 200; onTriggered: favsList.movedWithKeyboard = false }

                                Kirigami.WheelHandler {
                                    target: favsList
                                    filterMouseEvents: true
                                    verticalStepSize: 20 * Qt.styleHints.wheelScrollLines
                                    onWheel: { favsList.movedWithWheel = true; favsWheelTimer.restart() }
                                }
                                Timer { id: favsWheelTimer; interval: 200; onTriggered: favsList.movedWithWheel = false }

                                ScrollBar.vertical: ScrollBar {
                                    id: favsScrollBar
                                    z: 2; parent: favsList
                                    height: favsList.height
                                    anchors.right: favsList.right
                                    active: favsList.movedWithWheel
                                    contentItem: Rectangle {
                                        implicitWidth: 10; implicitHeight: 100
                                        radius: width / 2
                                        color: launcherMain.dimmedTextColor
                                        opacity: (favsScrollBar.active && favsScrollBar.size < 1.0) ? 0.75 : 0
                                        Behavior on opacity { NumberAnimation {} }
                                    }
                                }
                            }
                            // end favsList

                            // ── Draggable Horizontal Splitter (Most Recent Apps Height) ──
                            Item {
                                id: recentSplitter
                                visible: launcherAppList.recentAppsModel && launcherAppList.recentAppsModel.count > 0
                                Layout.fillWidth: true
                                Layout.preferredHeight: 12
                                Layout.topMargin: 4

                                Rectangle {
                                    anchors.centerIn: parent
                                    width: (recentSplitterMouse.containsMouse || recentSplitterMouse.pressed) ? 80 : 40
                                    height: (recentSplitterMouse.containsMouse || recentSplitterMouse.pressed) ? 4 : 2
                                    radius: height / 2
                                    color: recentSplitterMouse.pressed
                                        ? launcherMain.highlightColor
                                        : (recentSplitterMouse.containsMouse ? Qt.rgba(1, 1, 1, 0.7) : Qt.rgba(1, 1, 1, 0.3))
                                    Behavior on width { NumberAnimation { duration: 100 } }
                                    Behavior on height { NumberAnimation { duration: 100 } }
                                    Behavior on color { ColorAnimation { duration: 100 } }
                                }

                                MouseArea {
                                    id: recentSplitterMouse
                                    anchors.fill: parent
                                    hoverEnabled: true
                                    cursorShape: Qt.SplitVCursor
                                    property real dragStartY: 0
                                    property real dragStartHeight: 0
                                    onPressed: mouse => {
                                        var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                        dragStartY = pt.y
                                        dragStartHeight = launcherLayoutSettings.recentAppsHeight
                                        mouse.accepted = true
                                    }
                                    onPositionChanged: mouse => {
                                        if (!pressed) return
                                        var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                        var dy = dragStartY - pt.y
                                        var maxH = Math.max(160, launcherAppList.height * 0.72)
                                        launcherLayoutSettings.recentAppsHeight = Math.round(Math.max(64, Math.min(maxH, dragStartHeight + dy)))
                                    }
                                    onDoubleClicked: launcherLayoutSettings.recentAppsHeight = 130
                                }
                            }

                            // ── Most Recent Apps Bar (bottom of center panel) ──
                            Rectangle {
                                id: recentAppsBox
                                visible: launcherAppList.recentAppsModel && launcherAppList.recentAppsModel.count > 0
                                Layout.fillWidth: true
                                Layout.preferredHeight: launcherLayoutSettings.recentAppsHeight
                                Layout.minimumHeight: launcherLayoutSettings.recentAppsHeight
                                Layout.maximumHeight: launcherLayoutSettings.recentAppsHeight
                                Layout.bottomMargin: 4
                                clip: true
                                radius: 16
                                color: Qt.rgba(1, 1, 1, 0.08)
                                border.width: 1
                                border.color: Qt.rgba(1, 1, 1, 0.16)

                                ColumnLayout {
                                    anchors.fill: parent
                                    anchors.leftMargin: 14
                                    anchors.rightMargin: 14
                                    anchors.topMargin: 8
                                    anchors.bottomMargin: 6
                                    spacing: 4

                                    Text {
                                        text: i18n("Most Recent Apps")
                                        font.pointSize: 9.5
                                        font.weight: Font.DemiBold
                                        color: Qt.rgba(1, 1, 1, 0.72)
                                    }

                                    ListView {
                                        id: recentAppsListView
                                        Layout.fillWidth: true
                                        Layout.fillHeight: true
                                        orientation: ListView.Horizontal
                                        spacing: 12
                                        clip: true
                                        boundsBehavior: Flickable.StopAtBounds
                                        model: launcherAppList.recentAppsModel

                                        delegate: Item {
                                            id: recentAppDelegate
                                            required property var model
                                            required property int index

                                            width: launcherDialog.iconSize + 28
                                            height: recentAppsListView.height

                                            Rectangle {
                                                anchors.fill: parent
                                                radius: 12
                                                color: recentAppMouse.containsMouse ? launcherMain.contrastBgColor : "transparent"
                                                Behavior on color { ColorAnimation { duration: 100 } }
                                            }

                                            ColumnLayout {
                                                anchors.fill: parent
                                                anchors.margins: 4
                                                spacing: 4

                                                Kirigami.Icon {
                                                    Layout.preferredWidth: Math.max(24, Math.min(launcherDialog.iconSize * 0.85, recentAppsListView.height - 24))
                                                    Layout.preferredHeight: Layout.preferredWidth
                                                    Layout.alignment: Qt.AlignHCenter
                                                    source: model.decoration
                                                }

                                                Text {
                                                    Layout.fillWidth: true
                                                    text: ("name" in model ? model.name : model.display)
                                                    font.pointSize: 9
                                                    font.weight: Font.Medium
                                                    color: "#ffffff"
                                                    elide: Text.ElideRight
                                                    horizontalAlignment: Text.AlignHCenter
                                                }
                                            }

                                            MouseArea {
                                                id: recentAppMouse
                                                anchors.fill: parent
                                                hoverEnabled: true
                                                acceptedButtons: Qt.LeftButton | Qt.RightButton
                                                cursorShape: Qt.PointingHandCursor
                                                property int pressX: -1
                                                property int pressY: -1
                                                onPressed: mouse => {
                                                    if (mouse.button === Qt.LeftButton) {
                                                        pressX = mouse.x
                                                        pressY = mouse.y
                                                    }
                                                }
                                                onReleased: { pressX = -1; pressY = -1 }
                                                onCanceled: { pressX = -1; pressY = -1 }
                                                onPositionChanged: mouse => {
                                                    if (pressed && pressX !== -1 && launcherDragHelper.isDrag(pressX, pressY, mouse.x, mouse.y)) {
                                                        pressX = -1
                                                        pressY = -1
                                                        launcherIntegration.beginItemDrag(recentAppDelegate, model, -1)
                                                    }
                                                }
                                                onClicked: mouse => {
                                                    if (mouse.button === Qt.LeftButton) {
                                                        launcherAppList.recentAppsModel.trigger(index, "", null)
                                                        launcherDialog.toggle()
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        // end launcherAppList

                        // ── SearchList ─────────────────────────────────────────
                        ListView {
                            id: launcherSearchList
                            Layout.fillWidth:  true
                            Layout.fillHeight: true

                            visible: opacity > 0
                            opacity: launcherMain.searching ? 1.0 : 0.0
                            Behavior on opacity {
                                NumberAnimation { duration: 100; easing.type: Easing.OutQuart }
                            }

                            property real availableWidth: width - launcherFs.innerPadding
                            property bool movedWithWheel: false
                            property bool movedWithKeyboard: false
                            property bool suppressMouseHover: true
                            property bool userNavigated: false
                            property real lastMouseX: -1
                            property real lastMouseY: -1

                            function beginTypingSearch() {
                                suppressMouseHover = true
                                userNavigated = false
                                lastMouseX = -1
                                lastMouseY = -1
                                if (count > 0)
                                    currentIndex = 0
                                searchTypingTimer.restart()
                            }

                            focus: true
                            clip:  true
                            currentIndex: count > 0 ? 0 : -1
                            onCountChanged: {
                                if (count > 0 && (currentIndex < 0 || !userNavigated))
                                    currentIndex = 0
                            }
                            Keys.priority: Keys.AfterItem
                            Keys.forwardTo: [searchTextField]
                            interactive: height < contentHeight
                            boundsBehavior: Flickable.StopAtBounds
                            keyNavigationEnabled: false
                            keyNavigationWraps:   false
                            highlightResizeDuration: 0
                            highlightMoveDuration:   50

                            highlight: Rectangle {
                                width: launcherSearchList.availableWidth
                                radius: 10
                                z: -20
                                color: launcherMain.contrastBgColor
                            }

                            // ── AppListViewDelegate (inline) ──────────────────
                            delegate: Item {
                                id: listDelegate
                                required property var model
                                required property int index

                                property var triggerModel: launcherSearchList.model
                                property bool isSeparator: false

                                property bool hasActionList: (
                                    (model.favoriteId !== null) ||
                                    (("hasActionList" in model) && model.hasActionList !== null)
                                )

                                implicitWidth:  launcherSearchList.availableWidth
                                implicitHeight: launcherDialog.listIconSize + 16

                                function trigger() {
                                    triggerModel.trigger(index, "", null)
                                    launcherDialog.toggle()
                                }

                                RowLayout {
                                    anchors.fill: parent
                                    anchors.leftMargin: 8; anchors.rightMargin: 8
                                    spacing: 12
                                    Kirigami.Icon {
                                        implicitWidth:  launcherDialog.listIconSize
                                        implicitHeight: launcherDialog.listIconSize
                                        Layout.alignment: Qt.AlignLeft | Qt.AlignVCenter
                                        source: model.decoration
                                    }
                                    PlasmaComponents.Label {
                                        Layout.fillWidth: true
                                        text: ("name" in model ? model.name : model.display)
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        color: launcherMain.textColor
                                    }
                                }

                                MouseArea {
                                    anchors.fill: parent
                                    z: parent.z + 1
                                    acceptedButtons: Qt.LeftButton | Qt.RightButton
                                    cursorShape: Qt.PointingHandCursor
                                    hoverEnabled: !launcherSearchList.movedWithWheel
                                    property int pressX: -1
                                    property int pressY: -1
                                    onPressed: mouse => {
                                        if (mouse.button === Qt.LeftButton) {
                                            pressX = mouse.x
                                            pressY = mouse.y
                                        }
                                    }
                                    onReleased: { pressX = -1; pressY = -1 }
                                    onCanceled: { pressX = -1; pressY = -1 }
                                    onPositionChanged: mouse => {
                                        if (pressed && pressX !== -1 && launcherDragHelper.isDrag(pressX, pressY, mouse.x, mouse.y)) {
                                            pressX = -1
                                            pressY = -1
                                            launcherIntegration.beginItemDrag(listDelegate, model, -1)
                                            return
                                        }
                                        if (launcherSearchList.movedWithWheel || launcherSearchList.movedWithKeyboard || searchTypingTimer.running)
                                            return
                                        var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                        if (launcherSearchList.suppressMouseHover) {
                                            if (launcherSearchList.lastMouseX < 0) {
                                                launcherSearchList.lastMouseX = pt.x
                                                launcherSearchList.lastMouseY = pt.y
                                                return
                                            }
                                            var dx = pt.x - launcherSearchList.lastMouseX
                                            var dy = pt.y - launcherSearchList.lastMouseY
                                            if (dx * dx + dy * dy < 64)
                                                return
                                            launcherSearchList.suppressMouseHover = false
                                        }
                                        launcherSearchList.lastMouseX = pt.x
                                        launcherSearchList.lastMouseY = pt.y
                                        launcherSearchList.userNavigated = true
                                        launcherSearchList.currentIndex = index
                                    }
                                    onClicked: mouse => {
                                        if (mouse.button === Qt.RightButton) {
                                            if (listDelegate.hasActionList) {
                                                var al = model.actionList || []
                                                Tools.fillActionMenu(i18n, listActionMenu, al,
                                                    launcherIntegration.globalFavorites, model.favoriteId)
                                                listActionMenu.visualParent = listDelegate
                                                listActionMenu.open(mouse.x, mouse.y)
                                            }
                                        } else {
                                            listDelegate.trigger()
                                        }
                                    }
                                }

                                Item {
                                    id: listActionMenu
                                    property QtObject menu: null
                                    property Item visualParent: listDelegate
                                    property variant actionList
                                    onActionListChanged: refreshListMenu()
                                    function open(x, y) { if (menu) { if (x !== undefined) menu.open(x,y); else menu.open() } }
                                    function refreshListMenu() {
                                        if (menu) menu.destroy()
                                        if (!actionList) return
                                        menu = listMenuComp.createObject(listActionMenu)
                                        fillListMenu(menu, actionList)
                                    }
                                    function fillListMenu(m, items) {
                                        if (!items) return
                                        items.forEach(function(ai) {
                                            if (ai.subActions) {
                                                var sub = listSubMenuComp.createObject(m, {"actionItem": ai})
                                                fillListMenu(sub.submenu, ai.subActions)
                                            } else {
                                                listMenuItemComp.createObject(m, {"actionItem": ai})
                                            }
                                        })
                                    }
                                    Component {
                                        id: listMenuComp
                                        PlasmaExtras.Menu { visualParent: listActionMenu.visualParent }
                                    }
                                    Component {
                                        id: listSubMenuComp
                                        PlasmaExtras.MenuItem {
                                            property variant actionItem
                                            text: actionItem.text ? actionItem.text : ""
                                            icon: actionItem.icon ? actionItem.icon : null
                                            property PlasmaExtras.Menu submenu: PlasmaExtras.Menu {
                                                visualParent: parent.action
                                            }
                                        }
                                    }
                                    Component {
                                        id: listMenuItemComp
                                        PlasmaExtras.MenuItem {
                                            property variant actionItem
                                            text:      actionItem.text      ? actionItem.text      : ""
                                            enabled:   actionItem.type !== "title" && ("enabled" in actionItem ? actionItem.enabled : true)
                                            separator: actionItem.type === "separator"
                                            section:   actionItem.type === "title"
                                            icon:      actionItem.icon      ? actionItem.icon      : null
                                            checkable: actionItem.checkable ? actionItem.checkable : false
                                            checked:   actionItem.checked   ? actionItem.checked   : false
                                            onClicked: {
                                                var close = Tools.triggerAction(
                                                    listDelegate.triggerModel,
                                                    listDelegate.index,
                                                    actionItem.actionId,
                                                    actionItem.actionArgument)
                                                if (close) launcherDialog.closeAnimated()
                                            }
                                        }
                                    }
                                }
                            }
                            // end delegate

                            Connections {
                                target: runnerModel
                                function onQueryChanged() {
                                    launcherSearchList.model = runnerModel.modelForRow(0)
                                    launcherSearchList.currentIndex = 0
                                }
                                function onCountChanged() {
                                    if (!launcherSearchList.model && runnerModel.count > 0) {
                                        launcherSearchList.model = runnerModel.modelForRow(0)
                                        launcherSearchList.currentIndex = 0
                                    } else if (launcherSearchList.count > 0 && !launcherSearchList.userNavigated) {
                                        launcherSearchList.currentIndex = 0
                                    }
                                }
                                function onQueryFinished() {
                                    if (launcherSearchList.count > 0 && !launcherSearchList.userNavigated) {
                                        launcherSearchList.currentIndex = 0
                                    }
                                }
                            }

                            Loader {
                                anchors.centerIn: parent
                                width: launcherSearchList.width - Kirigami.Units.gridUnit * 4
                                active:  launcherSearchList.count === 0
                                visible: active
                                asynchronous: true
                                sourceComponent: PlasmaExtras.PlaceholderMessage {
                                    id: emptyHint
                                    iconName: "edit-none"
                                    opacity: 0
                                    text: i18nc("@info:status", "No matches")
                                    Connections {
                                        target: runnerModel
                                        function onQueryFinished() { emptyAnim.restart() }
                                    }
                                    NumberAnimation {
                                        id: emptyAnim
                                        duration: Kirigami.Units.longDuration
                                        easing.type: Easing.OutCubic
                                        property: "opacity"; target: emptyHint; to: 1
                                    }
                                }
                            }

                            Keys.onPressed: event => {
                                if (count < 1) return
                                const atFirst = currentIndex === 0
                                const atLast  = currentIndex === count - 1
                                switch (event.key) {
                                case Qt.Key_Up:
                                    if (!atFirst) { decrementCurrentIndex(); event.accepted = true }; break
                                case Qt.Key_Down:
                                    if (!atLast)  { incrementCurrentIndex(); event.accepted = true }; break
                                case Qt.Key_Return:
                                case Qt.Key_Enter:
                                    if (currentIndex < 0) currentIndex = 0
                                    if (currentItem) { currentItem.trigger(); event.accepted = true }; break
                                }
                                if (event.accepted) {
                                    userNavigated = true
                                    suppressMouseHover = true
                                    lastMouseX = -1
                                    lastMouseY = -1
                                    movedWithKeyboard = true
                                    searchKbTimer.restart()
                                }
                            }
                            Timer { id: searchKbTimer; interval: 200; onTriggered: launcherSearchList.movedWithKeyboard = false }
                            Timer { id: searchTypingTimer; interval: 400 }

                            Kirigami.WheelHandler {
                                target: launcherSearchList
                                filterMouseEvents: true
                                onWheel: { launcherSearchList.movedWithWheel = true; searchWheelTimer.restart() }
                            }
                            Timer { id: searchWheelTimer; interval: 200; onTriggered: launcherSearchList.movedWithWheel = false }

                            ScrollBar.vertical: ScrollBar {
                                id: searchScrollBar
                                z: 2
                                parent: launcherSearchList
                                height: launcherSearchList.height
                                anchors.right: launcherSearchList.right
                                active: launcherSearchList.movedWithWheel
                                contentItem: Rectangle {
                                    implicitWidth: 10; implicitHeight: 100
                                    radius: width / 2
                                    color: launcherMain.dimmedTextColor
                                    opacity: (searchScrollBar.active && searchScrollBar.size < 1.0) ? 0.75 : 0
                                    Behavior on opacity { NumberAnimation {} }
                                }
                            }
                        }
                        // end SearchList
                        }
                        // end center ColumnLayout

                        // ── Draggable Vertical Splitter (Right Panel Resize) ──
                        Item {
                            id: rightSplitter
                            visible: !launcherDialog.searchOnlyMode
                            anchors.right: rightSidebar.left
                            anchors.top: parent.top
                            anchors.bottom: parent.bottom
                            width: 20

                            Rectangle {
                                anchors.centerIn: parent
                                width: (rightSplitterMouse.containsMouse || rightSplitterMouse.pressed) ? 4 : 1.5
                                height: parent.height
                                radius: width / 2
                                color: rightSplitterMouse.pressed
                                    ? launcherMain.highlightColor
                                    : (rightSplitterMouse.containsMouse ? Qt.rgba(1, 1, 1, 0.7) : launcherMain.contrastBgColor)
                                Behavior on width { NumberAnimation { duration: 100 } }
                                Behavior on color { ColorAnimation { duration: 100 } }
                            }

                            MouseArea {
                                id: rightSplitterMouse
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.SplitHCursor
                                property real dragStartX: 0
                                property real dragStartWidth: 0
                                onPressed: mouse => {
                                    var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                    dragStartX = pt.x
                                    dragStartWidth = panelsContainer.effectiveRightWidth
                                    mouse.accepted = true
                                }
                                onPositionChanged: mouse => {
                                    if (!pressed) return
                                    var pt = mapToItem(panelsContainer, mouse.x, mouse.y)
                                    var dx = dragStartX - pt.x
                                    var maxW = Math.max(140, panelsContainer.usableWidth - panelsContainer.effectiveLeftWidth - 220)
                                    launcherLayoutSettings.rightPanelWidth = Math.round(Math.max(100, Math.min(maxW, dragStartWidth + dx)))
                                }
                                onDoubleClicked: launcherLayoutSettings.rightPanelWidth = 260
                            }
                        }

                        // ── Right Sidebar (Resizable Search Bar + Vertical Categories) ──
                        ColumnLayout {
                            id: rightSidebar
                            anchors.right: parent.right
                            anchors.rightMargin: launcherDialog.searchOnlyMode ? 0 : launcherFs.innerPadding
                            anchors.top: parent.top
                            anchors.bottom: launcherDialog.searchOnlyMode ? undefined : parent.bottom
                            height: launcherDialog.searchOnlyMode ? 54 : undefined
                            width: panelsContainer.effectiveRightWidth
                            clip: true
                            spacing: 0

                            Keys.priority: Keys.AfterItem
                            Keys.forwardTo: [searchTextField]

                            // ── SearchBar ─────────────────────────────────────
                            RowLayout {
                                id: launcherSearchBar
                                Layout.fillWidth: true
                                Layout.preferredHeight: 54
                                Layout.maximumHeight:   54

                                property alias textField: searchTextField

                                Kirigami.Icon {
                                    id: searchModeBtn
                                    source: {
                                        if (launcherDialog.searchOnlyMode)
                                            return Qt.resolvedUrl("icons/feather/search.svg")
                                        if (searchIconArea.containsMouse && launcherMain.showAllApps)
                                            return "go-previous-symbolic"
                                        return launcherMain.showAllApps
                                            ? Qt.resolvedUrl("icons/AppsIcon.svg")
                                            : "favorite-symbolic"
                                    }
                                    isMask: launcherDialog.searchOnlyMode || launcherMain.showAllApps
                                    color: launcherMain.dimmedTextColor
                                    Layout.preferredWidth:  26
                                    Layout.preferredHeight: 26
                                    MouseArea {
                                        id: searchIconArea
                                        anchors.fill: parent
                                        hoverEnabled: true
                                        cursorShape: Qt.PointingHandCursor
                                        enabled: !launcherDialog.searchOnlyMode
                                        onClicked: {
                                            if (launcherMain.showAllApps) {
                                                launcherDialog.searchOnlyMode = true
                                                searchTextField.forceActiveFocus()
                                            } else {
                                                launcherMain.showAllApps = true
                                                searchTextField.forceActiveFocus(Qt.BacktabFocusReason)
                                            }
                                        }
                                    }
                                }

                                TextField {
                                    id: searchTextField
                                    Layout.fillHeight: true
                                    Layout.fillWidth:  true
                                    font.pointSize: 16
                                    color: "#ffffff"
                                    placeholderText: launcherDialog.searchOnlyMode ? "Spotlight Search" : "Applications"
                                    placeholderTextColor: launcherMain.dimmedTextColor
                                    background: Rectangle { color: "transparent" }
                                    focus: true
                                    onTextChanged: {
                                        forceActiveFocus(Qt.ShortcutFocusReason)
                                        launcherSearchList.beginTypingSearch()
                                        runnerModel.query = text
                                    }
                                    Keys.onPressed: event => {
                                        if (event.key === Qt.Key_Escape) {
                                            event.accepted = true
                                            if (launcherMain.searching) clear()
                                            else launcherDialog.toggle()
                                        } else if (launcherMain.searching && (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)) {
                                            if (launcherSearchList.count > 0) {
                                                if (launcherSearchList.currentIndex < 0)
                                                    launcherSearchList.currentIndex = 0
                                                if (launcherSearchList.currentItem) {
                                                    launcherSearchList.currentItem.trigger()
                                                    event.accepted = true
                                                }
                                            }
                                        } else if (launcherMain.searching && (event.key === Qt.Key_Down || event.key === Qt.Key_Up)) {
                                            if (launcherSearchList.count > 0) {
                                                if (event.key === Qt.Key_Down && launcherSearchList.currentIndex < launcherSearchList.count - 1) {
                                                    launcherSearchList.incrementCurrentIndex()
                                                } else if (event.key === Qt.Key_Up && launcherSearchList.currentIndex > 0) {
                                                    launcherSearchList.decrementCurrentIndex()
                                                }
                                                launcherSearchList.userNavigated = true
                                                launcherSearchList.suppressMouseHover = true
                                                launcherSearchList.lastMouseX = -1
                                                launcherSearchList.lastMouseY = -1
                                                launcherSearchList.movedWithKeyboard = true
                                                searchKbTimer.restart()
                                                event.accepted = true
                                            }
                                        }
                                    }
                                }

                                RoundButton {
                                    id: menuBtn
                                    flat: true
                                    visible: !launcherDialog.searchOnlyMode
                                    down: viewMenu.status === PlasmaExtras.Menu.Open || pressed
                                    icon.name: "application-menu"
                                    icon.color: "#ffffff"
                                    background: Rectangle {
                                        color: menuBtn.down ? launcherMain.contrastBgColor : "transparent"
                                        radius: height / 2
                                    }
                                    onPressed: viewMenu.openRelative()
                                }
                                PlasmaExtras.Menu {
                                    id: viewMenu
                                    visualParent: menuBtn
                                    placement: PlasmaExtras.Menu.BottomPosedLeftAlignedPopup

                                    PlasmaExtras.MenuItem {
                                        text: i18n("Grid")
                                        icon: launcherMain.showAllApps ? "checkmark-symbolic" : ""
                                        onClicked: launcherMain.showAllApps = true
                                    }
                                    PlasmaExtras.MenuItem {
                                        text: i18n("List")
                                        icon: !launcherMain.showAllApps ? "checkmark-symbolic" : ""
                                        onClicked: launcherMain.showAllApps = false
                                    }
                                }
                            }

                            // ── Separator ─────────────────────────────────────
                            Rectangle {
                                Layout.fillWidth: true
                                height: 1.5
                                color: launcherMain.contrastBgColor
                                visible: !launcherDialog.searchOnlyMode
                            }

                            // ── Vertical Category List (Right Side) ───────────
                            ListView {
                                id: catList
                                Layout.fillWidth: true
                                Layout.fillHeight: true
                                Layout.topMargin: 12
                                visible: !launcherDialog.searchOnlyMode && launcherMain.showAllApps
                                clip: true
                                spacing: 4
                                boundsBehavior: Flickable.StopAtBounds
                                model: launcherAppList.appsCategoriesList

                                onCurrentIndexChanged: {
                                    if (currentItem && currentIndex >= 0)
                                        launcherAppList.updateShowedModel(model[currentIndex].modelIndex)
                                }

                                delegate: Item {
                                    id: catDelegate
                                    required property var model
                                    required property int index
                                    property bool selected: catList.currentIndex === index

                                    width: catList.width
                                    height: 42

                                    Rectangle {
                                        anchors.fill: parent
                                        radius: 10
                                        color: catDelegate.selected
                                            ? Qt.rgba(1, 1, 1, 0.22)
                                            : (catMouse.containsMouse ? Qt.rgba(1, 1, 1, 0.12) : "transparent")
                                        Behavior on color { ColorAnimation { duration: 100 } }
                                    }

                                    Text {
                                        anchors {
                                            left: parent.left
                                            right: parent.right
                                            verticalCenter: parent.verticalCenter
                                            leftMargin: 12
                                            rightMargin: 10
                                        }
                                        font.pointSize: 12.5
                                        font.weight: catDelegate.selected ? Font.DemiBold : Font.Normal
                                        text: model.name
                                        elide: Text.ElideRight
                                        color: "#ffffff"
                                        opacity: catDelegate.selected ? 1.0 : 0.78
                                    }

                                    MouseArea {
                                        id: catMouse
                                        anchors.fill: parent
                                        hoverEnabled: true
                                        cursorShape: Qt.PointingHandCursor
                                        onClicked: catList.currentIndex = index
                                    }
                                }
                            }

                            Item {
                                Layout.fillHeight: true
                                visible: !launcherDialog.searchOnlyMode && !launcherMain.showAllApps
                            }

                            // ── Bottom-Right Background Controls (Transparency & Blur) ──
                            Rectangle {
                                id: bgControlsCard
                                Layout.fillWidth: true
                                Layout.topMargin: 10
                                implicitHeight: bgControlsCol.implicitHeight + 24
                                radius: 12
                                color: Qt.rgba(1, 1, 1, 0.08)
                                border.width: 1
                                border.color: Qt.rgba(1, 1, 1, 0.14)
                                visible: !launcherDialog.searchOnlyMode

                                MouseArea {
                                    anchors.fill: parent
                                    onClicked: function(mouse) { mouse.accepted = true }
                                }

                                ColumnLayout {
                                    id: bgControlsCol
                                    anchors {
                                        left: parent.left
                                        right: parent.right
                                        verticalCenter: parent.verticalCenter
                                        margins: 12
                                    }
                                    spacing: 10

                                    // Transparency slider
                                    ColumnLayout {
                                        Layout.fillWidth: true
                                        spacing: 4

                                        RowLayout {
                                            Layout.fillWidth: true

                                            Text {
                                                text: i18n("Transparency")
                                                color: "#ffffff"
                                                opacity: 0.88
                                                font.pointSize: 10
                                                font.weight: Font.Medium
                                                Layout.fillWidth: true
                                                elide: Text.ElideRight
                                            }

                                            Text {
                                                text: Math.round(launcherLayoutSettings.bgTransparency * 100) + "%"
                                                color: "#ffffff"
                                                opacity: 0.72
                                                font.pointSize: 9.5
                                            }
                                        }

                                        Slider {
                                            id: transparencySlider
                                            Layout.fillWidth: true
                                            implicitHeight: 20
                                            from: 0.0
                                            to: 1.0
                                            stepSize: 0.01
                                            live: true
                                            value: launcherLayoutSettings.bgTransparency
                                            onMoved: launcherLayoutSettings.bgTransparency = value

                                            background: Rectangle {
                                                x: transparencySlider.leftPadding
                                                y: transparencySlider.topPadding + transparencySlider.availableHeight / 2 - height / 2
                                                width: transparencySlider.availableWidth
                                                height: 4
                                                radius: 2
                                                color: Qt.rgba(1, 1, 1, 0.22)

                                                Rectangle {
                                                    width: transparencySlider.visualPosition * parent.width
                                                    height: parent.height
                                                    radius: 2
                                                    color: Qt.rgba(1, 1, 1, 0.88)
                                                }
                                            }

                                            handle: Rectangle {
                                                x: transparencySlider.leftPadding + transparencySlider.visualPosition * (transparencySlider.availableWidth - width)
                                                y: transparencySlider.topPadding + transparencySlider.availableHeight / 2 - height / 2
                                                implicitWidth: 14
                                                implicitHeight: 14
                                                radius: 7
                                                color: "#ffffff"
                                                border.width: 1
                                                border.color: Qt.rgba(0, 0, 0, 0.25)
                                                scale: transparencySlider.pressed ? 1.15 : (transparencySlider.hovered ? 1.08 : 1.0)
                                                Behavior on scale { NumberAnimation { duration: 100 } }
                                            }
                                        }
                                    }

                                    // Blur slider
                                    ColumnLayout {
                                        Layout.fillWidth: true
                                        spacing: 4

                                        RowLayout {
                                            Layout.fillWidth: true

                                            Text {
                                                text: i18n("Blur")
                                                color: "#ffffff"
                                                opacity: 0.88
                                                font.pointSize: 10
                                                font.weight: Font.Medium
                                                Layout.fillWidth: true
                                                elide: Text.ElideRight
                                            }

                                            Text {
                                                text: Math.round(launcherLayoutSettings.bgBlur * 100) + "%"
                                                color: "#ffffff"
                                                opacity: 0.72
                                                font.pointSize: 9.5
                                            }
                                        }

                                        Slider {
                                            id: blurSlider
                                            Layout.fillWidth: true
                                            implicitHeight: 20
                                            from: 0.0
                                            to: 1.0
                                            stepSize: 0.01
                                            live: true
                                            value: launcherLayoutSettings.bgBlur
                                            onMoved: launcherLayoutSettings.bgBlur = value

                                            background: Rectangle {
                                                x: blurSlider.leftPadding
                                                y: blurSlider.topPadding + blurSlider.availableHeight / 2 - height / 2
                                                width: blurSlider.availableWidth
                                                height: 4
                                                radius: 2
                                                color: Qt.rgba(1, 1, 1, 0.22)

                                                Rectangle {
                                                    width: blurSlider.visualPosition * parent.width
                                                    height: parent.height
                                                    radius: 2
                                                    color: Qt.rgba(1, 1, 1, 0.88)
                                                }
                                            }

                                            handle: Rectangle {
                                                x: blurSlider.leftPadding + blurSlider.visualPosition * (blurSlider.availableWidth - width)
                                                y: blurSlider.topPadding + blurSlider.availableHeight / 2 - height / 2
                                                implicitWidth: 14
                                                implicitHeight: 14
                                                radius: 7
                                                color: "#ffffff"
                                                border.width: 1
                                                border.color: Qt.rgba(0, 0, 0, 0.25)
                                                scale: blurSlider.pressed ? 1.15 : (blurSlider.hovered ? 1.08 : 1.0)
                                                Behavior on scale { NumberAnimation { duration: 100 } }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        // end rightSidebar
                    }
                    // end RowLayout inside launcherMain
                }
                // end launcherMain
            }
            // end svgOffsetItem
        }
        // end FocusScope (mainItem)
    }
    // end PlasmaCore.Dialog

    Component.onCompleted: {
        rootModel.refreshed.connect(launcherDialog.reset)
        launcherDragHelper.dropped.connect(function() { launcherIntegration.clearDragState() })
        rootModel.refresh()
    }
}

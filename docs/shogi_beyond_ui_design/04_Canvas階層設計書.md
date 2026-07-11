# Unity Canvas階層設計書 v1.0

## Canvas階層とは
背景、パネル、文字、ボタンをどの順番・まとまりで配置するかを示す設計です。

```text
UIRoot
├─ BackgroundCanvas
│  ├─ BackgroundImage
│  ├─ CircuitDecorationTop
│  ├─ CircuitDecorationBottom
│  └─ ScanlineEffect
├─ MainCanvas
│  ├─ SafeAreaRoot
│  │  ├─ HeaderRoot
│  │  ├─ ContentRoot
│  │  └─ FooterRoot
│  └─ OutsideSafeAreaDecoration
├─ OverlayCanvas
│  ├─ ToastRoot
│  ├─ ModalDimmer
│  ├─ ModalRoot
│  ├─ LoadingRoot
│  └─ TransitionRoot
└─ DebugCanvas
```

## Canvas設定
- Reference Resolution：1080 × 1920
- Scale With Screen Size
- Match：0.5
- Pixel Perfect：無効

## 対局画面
```text
BattleScreen
├─ HeaderRoot
├─ EnemyCapturedRoot
├─ TurnRoot
├─ BoardRoot
│  ├─ BoardPerspectiveContainer
│  │  ├─ BoardFrame
│  │  ├─ GridRoot
│  │  ├─ HighlightRoot
│  │  ├─ PieceRoot
│  │  └─ EffectRoot
│  └─ CoordinateRoot
├─ SelfInfoRoot
├─ SelfCapturedRoot
└─ PieceInfoRoot
```

## 重要ルール
- 盤面81マスはGridLayoutGroupで生成
- 駒はPieceRootで一括管理
- ハイライトはHighlightRoot
- 演出はEffectRoot
- 文字はTextMeshPro

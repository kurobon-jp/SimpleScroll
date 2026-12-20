# SimpleScrollのAPI移行

移動管理はScrollerへ集約し、利用者には目的別の小さなAPIを提供する。1.xでは以下の旧APIをObsolete警告付きで維持する。削除は2.0で予定し、1.x内では削除しない。

## 時間指定とイージング

ListとGridの4種は次の引数を使う。

```csharp
scroll.SetPositionIndex(50, anchor: 0.5f, offset: 20f,
    duration: 0.3f, easing: ScrollEase.OutCubic);
scroll.SetScrollPosition(position, duration: 0.3f, easing: ScrollEase.Linear);
```

SetScrollPositionはFixedList、FixedGrid、SizedListで提供する。位置は従来どおり内部座標で、縦が正、横が負の方向へ末尾に進む。index指定のoffsetは軸に依存しない論理距離で、正値が末尾方向となる。anchorで整列し、offsetを加え、最後に範囲へ制限する。

Carouselは中央スナップを保ち、offsetを持たない。

```csharp
carousel.SetPositionIndex(3, duration: 0.3f, easing: ScrollEase.InOutCubic);
carousel.Next(duration: 0.2f);
carousel.Prev(duration: 0f);
carousel.SnapToNearest(duration: 0.2f, easing: ScrollEase.OutQuad);
```

既定値は0.3秒とOutCubic。durationが0なら即時移動し、正なら非スケール時間で補間して指定時間に到達する。負値、NaN、無限大のduration、および未定義のeasingは例外となる。offsetも有限値を指定する。組み込みの7種類のイージングはenumで選び、カスタムデリゲートや外部ライブラリは使わない。

LazyLayoutは実測で目的地が変わる場合も残り時間で補正し、毎回durationをリセットしない。時間経過後の追加実測による位置補正は即時反映する。停止、ユーザー操作、別の移動要求で進行中の移動を解除する。ドラッグ慣性と自動スナップの物理挙動は従来のままで、時間指定は明示的な移動APIに適用する。

旧bool smoothオーバーロードは警告付きで残す。smoothがfalseならduration 0、trueなら0.3秒とOutCubicへ転送する。従来の追従係数による補間と同じ動きや所要時間を保証する変換ではない。新しいコードではdurationを明示する。

```csharp
// 旧APIと移行先
scroll.SetPositionIndex(50, 0.5f, false);
scroll.SetPositionIndex(50, anchor: 0.5f, duration: 0f);

scroll.SetPositionIndex(50, smooth: true);
scroll.SetPositionIndex(50, duration: 0.3f, easing: ScrollEase.OutCubic);
```

旧3引数と、anchor省略時の旧bool引数はそれぞれ専用オーバーロードで受ける。新旧双方にoptionalなsmoothを設けず、引数省略時のオーバーロードを曖昧にしない。NextとPrevの引数なしメソッドも残す。

## 非同期のindex指定

5種すべてにSetPositionIndexAsyncを提供する。標準Taskを返し、外部の非同期ライブラリに依存しない。ListとGridにはanchor、offset、duration、easing、cancellationTokenを指定できる。Carouselにはoffsetとanchorはなく、duration、easing、cancellationTokenを指定する。

```csharp
await scroll.SetPositionIndexAsync(50, duration: 0.3f,
    easing: ScrollEase.OutCubic, cancellationToken: token);
```

Taskは位置到達時に完了する。LazyLayoutは、実測に追従するindex要求が解決するまで待つ。durationが0の場合、即時に移動できるScrollではTaskも即時完了し、LazyLayoutでは次の配置更新まで待つ。Taskの完了を全Canvasの描画完了通知として扱わない。

保留中の要求はStopScroll、別の同期・非同期移動、ドラッグや有効なホイール操作、正規化位置の指定、コンポーネントの無効化・破棄、データソースの差し替えでキャンセルする。LazyLayoutでは追従indexが無効になった場合もキャンセルする。到達済みの要求は、通知リスナーが次の移動を開始しても成功を維持する。

CancellationTokenはUnityの更新でポーリングする。あらかじめ取消済みのtokenは新しい移動を始めず、現在の移動にも影響しない。移動中のtoken取消は次の更新で停止とTaskの取消を行う。取消をawaitするとOperationCanceledExceptionとなる。

データ未設定・空データなら完了済みTaskを返す。データがある無効化中のコンポーネントで開始するとInvalidOperationExceptionで失敗する。引数の検証は同期APIと同じく呼び出し時に行い、セル生成・レイアウト中の例外は保留中のTaskも失敗として完了させる。

メインスレッドから呼び出す。非同期要求ごとにTaskCompletionSourceを作るが、同期APIでは作らない。フレームごとのTask生成やTask.Yieldによる待機ループ、コルーチン、token取消コールバックからのUnity API呼び出しは行わない。

## 停止とCarouselのスナップ

全Scrollで現在位置に止める場合は正式APIのStopScrollを使う。速度、目標位置、セル追従を解除した後、停止前の速度を渡してOnStopScrollを1回呼ぶ。Carouselでもセルの途中で停止する。

```csharp
scroll.StopScroll();
```

Carouselで最寄りセルへ移動する場合は、停止とは独立した操作として指定する。

```csharp
carousel.SnapToNearest();       // 最寄りセルへスムーズに移動
carousel.SnapToNearest(duration: 0f); // 即時移動
```

StopScrollは非推奨化しない。従来CarouselでStopScrollに含まれていたスナップは分離する。停止後に最寄りセルへ移動したい場合は、StopScrollとSnapToNearestを順に呼ぶ。SnapToNearestは現在位置から最寄りセルを選び、停止前の速度方向によるセル送りは行わない。

## レイアウト更新と位置変更

位置指定付きRefreshは正式APIとして維持し、非推奨化しない。更新と表示位置を一度に指定し、セルの更新前に移動先を決定する。

```csharp
scroll.Refresh(1f, false); // 表示中のセルを維持し、更新後は末尾を表示
```

用途に応じて3つのAPIを使い分ける。

| API | 用途 |
| --- | --- |
| Refresh(normalizedPosition, isRefreshVisibleCells) | データ・レイアウト更新と表示位置を一度に指定する |
| Refresh(isRefreshVisibleCells) | 位置を指定せずデータ・レイアウトを更新する |
| SetNormalizedPosition(normalizedPosition) | 再バインドせず、位置だけを変更する |

RefreshとSetNormalizedPositionを別々に呼ぶことを移行要件にしない。同じタイミングで連続して呼ぶ場合はセル更新を挟まないが、呼び出しをまたぐ実行タイミングを利用者に管理させない。

位置だけを変える場合はSetNormalizedPositionだけを呼ぶ。セルの再バインドやRefreshは実行しない。0が先頭、1が末尾で、範囲外は0から1へ制限される。移動中の目標とセル追従は解除する。有限のレイアウト範囲を初期化するため、データを初めて設定した直後は先にRefreshを呼ぶ。

LazyLayoutは可視セルの実測後にも正規化位置を補正する。ループするCarouselには有限範囲がないため、正規化位置指定は適用されない。

## Scrollを継承する場合

目標位置を毎フレーム渡す旧UpdatePositionは、移動の開始とフレーム更新に分ける。

```csharp
// 移動を要求するとき
MoveToPosition(position, duration: 0.3f, easing: ScrollEase.OutCubic);

// 毎フレームの更新はBaseScrollのLateUpdateが実行する。
// 独自のLateUpdateで更新する場合だけUpdatePosition()を呼ぶ。
```

旧UpdatePositionの引数付きオーバーロードは、目標を更新して新しい更新処理へ転送する。既存の継承コードは警告付きでコンパイルできる。

OnStopScrollは停止後の拡張処理として維持する。フックが呼ばれる時点では速度と移動目標が解除されており、フック内から別の移動を開始することもできる。一般的な追従情報の解除はOnScrollInterruptedで行う。このフックは停止以外にも、別の移動要求、ユーザー操作、コンポーネントの無効化で呼ばれる。CarouselのスナップをOnStopScrollへ結び付けない。

## 継続して使うAPIと保留する変更

StopScroll、SetDataSource、Refreshの両オーバーロード、SetPositionIndex、SetScrollPosition、位置参照プロパティ、操作可否プロパティ、状態イベント、CarouselのNextとPrevは維持する。役割が明確なAPIを名前だけの理由で非推奨にしない。

SetPositionIndexとSetScrollPositionはdurationとeasingによる移動へ移行し、旧bool引数を警告付きで維持する。Carouselのindexはループ上の位置、その他のScrollのindexはデータindexとして扱う。位置指定の単位はRectTransformと同じで、現在の直接座標は縦が正、横が負の方向へ末尾に進む。

Range、VisibleRange、OnVisibleRangeChanged、Repositionは、非連続な可視index表現の置換先が確定するまで非推奨化しない。IndexedDictionaryも1.xでは公開を維持し、内部化は2.0の互換性見直しで判断する。

An untyped `default` as the second argument is ambiguous between the legacy bool and duration overloads. Use `duration: 0f` for immediate movement, or `false` / `default(bool)` for the legacy overload.

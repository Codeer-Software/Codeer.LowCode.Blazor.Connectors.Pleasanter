# このアプリが使うプリザンターのサイト

サイト ID は下の値をそのまま使う (GetSiteIdByTitle で引き直さなくてよい)。
項目はプリザンターの内部名 (Title / ClassA / NumA / DateA / Status / DescriptionA …) で保存されている。利用者への返事では下の「表示名」で書く。

## 取引先 (SiteId = 215・記録テーブル・レコード ID は ResultId)

| 表示名 | 内部名 | 備考 |
|---|---|---|
| 会社名 | Title | |
| 業種 | ClassA | 製造 / 物流 / 食品 / 建設 / 情報通信 |
| 電話番号 | ClassB | |
| 備考 | DescriptionA | |

## 案件 (SiteId = 216・記録テーブル・レコード ID は ResultId)

| 表示名 | 内部名 | 備考 |
|---|---|---|
| 案件名 | Title | |
| 取引先 | ClassA | 取引先 (SiteId 215) の ResultId を文字で持つリンクの項目。会社名を出すときは取引先を引く |
| 区分 | ClassB | 新規 / 追加 / 保守 |
| 状況 | Status | 100 = 見込み, 200 = 提案中, 300 = 受注, 900 = 失注 |
| 金額 | NumA | 円 |
| 受注日 | DateA | |
| 確認済 | CheckA | |
| メモ | DescriptionA | |
| 資料 | AttachmentsA | 添付ファイル (返事には通常不要) |

## 作業 (SiteId = 217・期限付きテーブル・レコード ID は IssueId)

| 表示名 | 内部名 | 備考 |
|---|---|---|
| 作業名 | Title | |
| 案件 | ClassA | 案件 (SiteId 216) の ResultId を文字で持つリンクの項目。案件名を出すときは案件を引く |
| 担当者 | ClassB | 佐藤 / 鈴木 / 高橋 / 田中 |
| 状況 | Status | 100 = 未着手, 150 = 準備中, 200 = 実施中, 300 = レビュー中, 900 = 完了, 910 = 保留 |
| 開始 | StartTime | |
| 完了 | CompletionTime | |
| 作業量 | WorkValue | |
| 進捗率 | ProgressRate | % |

## 請求書 (SiteId = 18825・記録テーブル・レコード ID は ResultId)

| 表示名 | 内部名 | 備考 |
|---|---|---|
| 件名 | Title | |
| 請求書番号 | ClassA | |
| 請求元 | ClassB | 見本機工 / 架空ベアリング / サンプル電機 / テスト油圧 |
| 担当者 | ClassC | 佐藤 / 鈴木 / 高橋 / 田中 |
| 状態 | Status | 100 = 未確認, 200 = 確認済, 300 = 支払済, 400 = 差戻 |
| 請求日 | DateA | |
| 支払期限 | DateB | |
| 小計 | NumA | 円 |
| 消費税 | NumB | 円 |
| 合計 | NumC | 円 (税込) |
| 備考 | DescriptionA | |

## 請求明細 (SiteId = 18826・記録テーブル・レコード ID は ResultId)

| 表示名 | 内部名 | 備考 |
|---|---|---|
| 品名 | Title | |
| 請求書 | ClassA | 請求書 (SiteId 18825) の ResultId を文字で持つリンクの項目 |
| 単位 | ClassB | |
| 数量 | NumA | |
| 単価 | NumB | 円 |
| 金額 | NumC | 円 |

## 使い方のヒント

- 「取引先ごとの案件の金額」のような集計は、案件を GetItems で取り、取引先 (ClassA の ID) ごとに自分で合計してから、取引先の会社名を引いて答える
- 案件の状況は数字で保存されている。絞り込むときは数字を使い、返事では名前 (見込み / 提案中 / 受注 / 失注) で書く

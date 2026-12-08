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
| 状況 | Status | |
| 開始 | StartTime | |
| 完了 | CompletionTime | |
| 作業量 | WorkValue | |
| 進捗率 | ProgressRate | % |

## 使い方のヒント

- 「取引先ごとの案件の金額」のような集計は、案件を GetItems で取り、取引先 (ClassA の ID) ごとに自分で合計してから、取引先の会社名を引いて答える
- 案件の状況は数字で保存されている。絞り込むときは数字を使い、返事では名前 (見込み / 提案中 / 受注 / 失注) で書く

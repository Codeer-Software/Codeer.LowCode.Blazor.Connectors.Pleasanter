//請求書: 画像・PDF を AI (Analyzer) で読み取って項目と明細に入れ、保存でプリザンターの「請求書」と「請求明細」に書く

//AI の読み取りが終わったら、請求元を候補に寄せ、明細から金額を補って、請求書の合計欄と突き合わせる
void Analyzer_DataImportCompleted()
{
    //請求元: 候補と一致しなかったとき (「株式会社 見本機工」など) は、原文から法人格と空白を除いて候補に寄せる
    if (string.IsNullOrEmpty(Supplier.Value) && !string.IsNullOrEmpty(SupplierRaw.Value))
    {
        var raw = SupplierRaw.Value.Replace("株式会社", "").Replace("(株)", "").Replace("（株）", "").Replace("有限会社", "").Replace(" ", "").Replace("　", "");
        foreach (var candidate in new[] { "見本機工", "架空ベアリング", "サンプル電機", "テスト油圧" })
        {
            if (raw.Contains(candidate) || candidate.Contains(raw))
            {
                Supplier.Value = candidate;
                break;
            }
        }
    }
    decimal lineSum = 0;
    foreach (var row in Lines.Rows)
    {
        if (row.Amount.Value == null && row.Quantity.Value != null && row.UnitPrice.Value != null)
        {
            row.Amount.Value = (decimal)row.Quantity.Value * (decimal)row.UnitPrice.Value;
        }
        lineSum += row.Amount.Value ?? 0;
    }
    if (Subtotal.Value == null && Lines.Rows.Count > 0) Subtotal.Value = lineSum;
    if (Tax.Value == null && Subtotal.Value != null) Tax.Value = Math.Floor((decimal)Subtotal.Value / 10);
    if (Total.Value == null && Subtotal.Value != null) Total.Value = (decimal)Subtotal.Value + (Tax.Value ?? 0);

    if (Lines.Rows.Count > 0 && Subtotal.Value != null && lineSum != (decimal)Subtotal.Value)
    {
        Toaster.Warn("明細の金額の合計 (" + lineSum.ToString("#,0") + " 円) と小計 (" + ((decimal)Subtotal.Value).ToString("#,0") + " 円) が合いません。明細を確かめてください");
    }
    else
    {
        Toaster.Info("読み取りました。内容を確かめて「プリザンターに登録」を押してください");
    }
}

//明細を直したら、金額と合計を計算し直す
void Lines_OnDataChanged()
{
    decimal subtotal = 0;
    foreach (var row in Lines.Rows)
    {
        if (row.Quantity.Value != null && row.UnitPrice.Value != null)
        {
            row.Amount.Value = (decimal)row.Quantity.Value * (decimal)row.UnitPrice.Value;
        }
        subtotal += row.Amount.Value ?? 0;
    }
    Subtotal.Value = subtotal;
    Tax.Value = Math.Floor(subtotal / 10);
    Total.Value = subtotal + (Tax.Value ?? 0);
}

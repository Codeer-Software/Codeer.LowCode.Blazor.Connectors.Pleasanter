//作業の一括更新: 選んだ行 (IsSelected) にまとめて値を入れる。書き込みは保存ボタン (変えた行がまとめてプリザンターに書かれる)

int SelectedCount()
{
    var count = 0;
    foreach (var row in Tasks.Rows)
    {
        if (row.IsSelected.Value == true) count++;
    }
    return count;
}

void SelectAllButton_OnClick()
{
    foreach (var row in Tasks.Rows) row.IsSelected.Value = true;
}

void ClearSelectionButton_OnClick()
{
    foreach (var row in Tasks.Rows) row.IsSelected.Value = false;
}

bool CheckSelected()
{
    if (SelectedCount() > 0) return true;
    Toaster.Warn("作業を選んでください");
    return false;
}

//完了にする: 状況を完了 (900)、進捗率を 100 にする
void CompleteButton_OnClick()
{
    if (!CheckSelected()) return;
    var count = 0;
    foreach (var row in Tasks.Rows)
    {
        if (row.IsSelected.Value != true) continue;
        row.Status.Value = 900;
        row.ProgressRate.Value = 100;
        count++;
    }
    Toaster.Info(count + " 件を完了にしました。「保存」でプリザンターに書き込みます");
}

void PostponeButton_OnClick()
{
    if (!CheckSelected()) return;
    var count = 0;
    foreach (var row in Tasks.Rows)
    {
        if (row.IsSelected.Value != true || row.CompletionTime.Value == null) continue;
        row.CompletionTime.Value = ((DateTime)row.CompletionTime.Value).AddDays(7);
        count++;
    }
    Toaster.Info(count + " 件の完了日を 1 週間延ばしました。「保存」でプリザンターに書き込みます");
}

void AssignButton_OnClick()
{
    if (!CheckSelected()) return;
    if (string.IsNullOrEmpty(NewAssignee.Value))
    {
        Toaster.Warn("担当者を選んでください");
        return;
    }
    var count = 0;
    foreach (var row in Tasks.Rows)
    {
        if (row.IsSelected.Value != true) continue;
        row.Assignee.Value = NewAssignee.Value;
        count++;
    }
    Toaster.Info(count + " 件の担当者を " + NewAssignee.Value + " に変えました。「保存」でプリザンターに書き込みます");
}

using System.Diagnostics;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DevicesPageTests
{
    [Fact]
    public void Page_with_5000_devices_builds_and_refreshes_quickly()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false, deviceCount: 5000);
            var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
            using var page = new DevicesPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
            page.Localize();

            // Thiết bị mẫu số 8 đã xoá mềm → không hiện mặc định
            Assert.Equal(4999, page.VisibleDeviceCount);
            Assert.Equal(4999 * 12, page.VisibleChannelCount);

            // Trạng thái sống đổi mỗi giây → dựng lại lưới phải nhanh (lọc + sắp xếp 5 000 dòng, 60 000 kênh)
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 5; i++)
            {
                demo.DeviceCatalog.SimulateTick();
                page.Poll();
            }

            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 2500, $"5 lần làm mới mất {watch.ElapsedMilliseconds} ms");
        });
    }

    [Fact]
    public void Live_state_changes_do_not_rebuild_list_selection_or_channel_chips()
    {
        // Lỗi đã gặp 2026-11-21: mỗi nhịp trạng thái sống (~1,5 s) dựng lại cả danh sách, xoá rồi chọn lại dòng và tạo lại chip kênh ⇒ nhấp nháy
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
            using var page = new DevicesPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }))
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000),
                ShowInTaskbar = false,
                Size = new Size(1200, 700),
            };
            page.Show();
            page.Localize();
            var grid = page.DeviceGrid;
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[3].Cells[1];
            grid.Rows[3].Selected = true;
            Application.DoEvents();
            var selectedName = grid.Rows[3].Cells["name"].Value;
            var rebuilds = page.DeviceRebuildCount;
            var detailRebuilds = page.DetailRebuildCount;

            for (var i = 0; i < 20; i++)
            {
                demo.DeviceCatalog.SimulateTick();
                page.Poll();
                Application.DoEvents();
            }

            Assert.Equal(rebuilds, page.DeviceRebuildCount);
            Assert.Equal(detailRebuilds, page.DetailRebuildCount);
            var selected = Assert.Single(grid.SelectedRows.Cast<DataGridViewRow>());
            Assert.Equal(3, selected.Index);
            Assert.Equal(selectedName, grid.Rows[3].Cells["name"].Value);
            page.Close();
        });
    }

    [Fact]
    public void Every_status_code_has_text_in_both_languages()
    {
        var keys = UiText.AllKeys();
        var expected = Enum.GetNames<DeviceIssue>().Select(n => "DevIssue_" + n)
            .Concat(Enum.GetNames<DeviceField>().Select(n => "Field_" + n))
            .Concat(Enum.GetNames<DeviceConnectionState>().Select(n => "DevState_" + n))
            .Concat(Enum.GetNames<ConnectionTestOutcome>().Select(n => "DevTest_" + n))
            .Concat(Enum.GetNames<ImportAction>().Select(n => "Import_" + n))
            .Concat(Enum.GetNames<BatchError>().Select(n => "BulkError_" + n))
            .Concat(Enum.GetNames<WorkbookIssue>().Select(n => "Xlsx_Issue_" + n));

        Assert.All(expected, k => Assert.Contains(k, keys));
    }

    [Fact]
    public void Dialogs_show_translated_text_in_both_languages()
    {
        Sta.Run(() =>
        {
            var keys = UiText.AllKeys();
            var errors = new RecordingErrorReporter();
            var profiles = new[] { new DeviceProfile("ADAM-6060", "ADAM-6060", "ADAM60XX", 502, 6, 6) };
            var preview = new ImportPreview([new ImportPreviewRow(ImportSheet.Devices, 2, "A", ImportAction.Error, [], [new DeviceProblem(DeviceIssue.HostInvalid, DeviceField.Host)])]);
            UiText.ResetMissingKeys();
            try
            {
                foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
                {
                    UiText.SetCulture(culture);
                    var dialogs = new DeviceDialogBase[]
                    {
                        new BulkCreateDialog(profiles, [new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1)], null, _ => [], _ => null, errors),
                        new BulkEditDialog(3, [new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1)], _ => null, errors),
                        new DeleteDevicesDialog(new DeleteImpact(7, 3, 1), ["A", "B", "C", "D", "E", "F", "G"], errors),
                        new ImportPreviewDialog("a.xlsx", preview, () => null, errors),
                        new ChannelEditDialog(2, null, _ => null, errors),
                        new ChannelAddDialog([new ChannelDeviceChoice(Guid.NewGuid(), "Thiết bị A", "Thiết bị A", profiles[0], [])], null, _ => null, errors),
                        new DeleteChannelsDialog(new ChannelDeleteImpact(7, 1, 2, 3), ["A DI0", "A DI1"], ["AL"], errors),
                    };
                    foreach (var dialog in dialogs)
                    {
                        using (dialog)
                        {
                            AssertNoRawKeys(dialog, keys);
                        }
                    }

                    using var editor = new DeviceEditorDialog(profiles, [new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1)], (_, _, _) => null,
                        _ => Task.FromResult(new ConnectionTestResult(ConnectionTestOutcome.Unknown, string.Empty)), errors);
                    editor.BeginAdd(null);
                    AssertNoRawKeys(editor, keys);
                }
            }
            finally
            {
                UiText.SetCulture(UiText.Vietnamese);
            }

            Assert.Empty(UiText.MissingKeys);
        });
    }

    private static void AssertNoRawKeys(Control control, IReadOnlySet<string> keys)
    {
        Assert.False(keys.Contains(control.Text), $"{control.GetType().Name}: đang hiện khoá '{control.Text}'");
        if (control is DataGridView grid)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                Assert.False(keys.Contains(column.HeaderText), $"Cột đang hiện khoá '{column.HeaderText}'");
            }
        }

        foreach (Control child in control.Controls)
        {
            AssertNoRawKeys(child, keys);
        }
    }
}

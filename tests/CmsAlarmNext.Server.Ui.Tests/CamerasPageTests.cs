using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-05: trang Camera và các hộp thoại (dữ liệu mẫu, không mở kết nối).</summary>
public sealed class CamerasPageTests : IDisposable
{
    private readonly RecordingErrorReporter _errors = new();

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        Assert.Empty(_errors.Reports);
    }

    [Fact]
    public void Every_camera_code_has_text_in_both_languages()
    {
        var keys = UiText.AllKeys();
        var expected = Enum.GetNames<CameraIssue>().Select(n => "CamIssue_" + n)
            .Concat(Enum.GetNames<CameraField>().Select(n => "CamField_" + n))
            .Concat(Enum.GetNames<CameraType>().Select(n => "CamType_" + n))
            .Concat(Enum.GetNames<CameraConnectionState>().Select(n => "CamState_" + n))
            .Concat(Enum.GetNames<CameraStatusReason>().Select(n => "CamReason_" + n))
            .Concat(Enum.GetNames<VmsChannelState>().Select(n => "VmsState_" + n))
            .Concat(Enum.GetNames<VmsChannelAvailability>().Select(n => "VmsChannel_" + n))
            .Concat(Enum.GetNames<VmsCoreState>().Select(n => "VmsCoreState_" + n))
            .Concat(Enum.GetNames<VmsCoreFault>().Select(n => "VmsCoreFault_" + n));

        Assert.All(expected, k => Assert.Contains(k, keys));
    }

    [Fact]
    public void Page_lists_filters_and_searches_sample_cameras()
    {
        WithPage((page, demo) =>
        {
            var all = demo.Services.Cameras.GetCameras();
            Assert.Equal(all.Count(c => !c.Deleted), page.VisibleCount);

            page.SelectState(CamerasPage.StateFilter.Disconnected);
            Assert.Equal(2, page.VisibleCount);
            page.SelectState(CamerasPage.StateFilter.Disabled);
            Assert.Equal("Đầu ghi kho — kênh 4", Assert.Single(page.VisibleCameras).Settings.Name);
            page.SelectState(CamerasPage.StateFilter.All);

            page.Search("VMS Kho");   // theo tên máy chủ VMS
            Assert.Equal(3, page.VisibleCount);
            page.Search("192.168.0.101");
            Assert.Equal("Cổng chính", Assert.Single(page.VisibleCameras).Settings.Name);
            page.Search(string.Empty);

            var row = page.VisibleCameras.ToList().FindIndex(c => c.Settings.Name == "Sân sau");
            Assert.Equal("Mất kết nối — camera từ chối tài khoản / mật khẩu", page.Grid.Rows[row].Cells["state"].Value);
            Assert.Equal("Dahua / KBVISION", page.Grid.Rows[row].Cells["type"].Value);
            row = page.VisibleCameras.ToList().FindIndex(c => c.Settings.Name == "Cổng chính");
            Assert.Equal("H264 1920×1080", page.Grid.Rows[row].Cells["codec"].Value);
        });
    }

    [Fact]
    public void Column_and_sort_choices_are_remembered_without_losing_other_pages()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var store = demo.Services.Preferences;
            store.Save(new UiPreferences("vi", new DevicesPagePreferences(SortColumn: "host")));
            using (var page = NewPage(demo, out _))
            {
                Assert.False(page.IsColumnVisible("note"));
                page.SetColumnVisible("note", true);
                page.SetColumnVisible("codec", false);
                page.SortBy("type", false);
            }

            store.Save(new UiPreferences("en"));   // cửa sổ chính chỉ ghi ngôn ngữ
            using var again = NewPage(demo, out _);

            Assert.True(again.IsColumnVisible("note"));
            Assert.False(again.IsColumnVisible("codec"));
            Assert.Equal(("type", false), again.Sort);
            Assert.Equal("host", store.Load().Devices?.SortColumn);
            Assert.Equal("en", store.Load().Language);
        });
    }

    [Fact]
    public void Unchanged_catalog_is_not_rebuilt()
    {
        WithPage((page, _) =>
        {
            var rebuilds = page.RebuildCount;
            for (var i = 0; i < 5; i++)
            {
                page.Poll();
            }

            Assert.Equal(rebuilds, page.RebuildCount);
        });
    }

    [Fact]
    public void Live_status_change_updates_the_row_without_rebuilding_the_list()
    {
        // Như trang Thiết bị: mỗi nhịp dựng lại danh sách làm nháy và mất dòng đang chọn
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var live = new LiveCatalog(demo.Services.Cameras);
            var session = new AdminSession(demo.Services.Auth, _errors);
            using var page = new CamerasPage(new PageContext(demo.Services with { Cameras = live }, session, new AdminGate(session), _ => { }));
            page.Localize();
            var camera = page.VisibleCameras.Single(c => c.Settings.Name == "Cổng chính");
            var row = page.VisibleCameras.ToList().IndexOf(camera);
            page.SelectCameras([camera.Id]);
            var rebuilds = page.RebuildCount;

            live.Set(camera.Id, new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.StreamLost));
            page.Poll();

            Assert.Equal(rebuilds, page.RebuildCount);
            Assert.Equal("Mất kết nối — mất hình, VMS Core đang kéo lại", page.Grid.Rows[row].Cells["state"].Value);
            Assert.Equal(row, Assert.Single(page.Grid.SelectedRows.Cast<DataGridViewRow>()).Index);

            // Đang lọc theo trạng thái thì phải dựng lại để dòng rời khỏi / vào danh sách
            page.SelectState(CamerasPage.StateFilter.Disconnected);
            Assert.Contains(page.VisibleCameras, c => c.Id == camera.Id);
            live.Set(camera.Id, new CameraStatus(CameraConnectionState.Connected));
            page.Poll();
            Assert.DoesNotContain(page.VisibleCameras, c => c.Id == camera.Id);
        });
    }

    [Fact]
    public void Servers_and_core_tabs_work_on_sample_data()
    {
        WithPage((page, demo) =>
        {
            page.ShowServersTab();
            Assert.Equal(2, page.ServersPanel.ServerCount);
            page.ServersPanel.Select(DemoCameras.OfficeServer);
            Pump(page.ServersPanel.TestSelectedAsync());
            Assert.Contains("12", page.ServersPanel.ResultText, StringComparison.Ordinal);

            page.ShowCoreTab();
            Assert.Equal(UiText.Get("VmsCore_Sample"), page.CorePanel.StateText);
            Pump(page.CorePanel.RestartAsync());
            Assert.Equal(UiText.Get("VmsCore_Sample"), page.CorePanel.ResultText);
        });
    }

    [Fact]
    public void Adding_vms_channels_is_a_visible_button_on_both_tabs()
    {
        // Chủ dự án 2026-11-24: lệnh nằm trong menu Khác thì không thấy
        WithPage((page, _) =>
        {
            foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
            {
                UiText.SetCulture(culture);
                var buttons = Descendants(page).OfType<Button>().ToList();
                foreach (var key in new[] { "Cam_AddChannelsButton", "Vms_AddChannels" })
                {
                    Assert.NotNull(UiIcons.IconOf(Assert.Single(buttons, b => b.Text == UiText.Get(key))));
                }
            }
        });
    }

    [Fact]
    public void Server_tab_adds_channels_of_the_selected_server()
    {
        WithServersPanel((panel, opened, _) =>
        {
            panel.Select(DemoCameras.WarehouseServer);
            panel.AddChannelsToSelected();

            Assert.Equal([DemoCameras.WarehouseServer], opened);
            Assert.Equal("VMS Kho: Đã thêm 3 camera từ VMS Pro", panel.ResultText);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_adding_a_server_channels_are_offered_once(bool accept)
    {
        WithServersPanel((panel, opened, saved) =>
        {
            var asked = new List<string>();
            panel.AskAddChannels = server =>
            {
                asked.Add(server.Settings.Name);
                return accept;
            };
            panel.Open(null);
            Assert.Equal(["VMS mới"], asked);
            Assert.Equal(accept ? [saved()] : [], opened);

            // Sửa máy chủ có sẵn thì không hỏi
            panel.Open(new VmsServer(DemoCameras.OfficeServer, 1, Server.Settings, true, false));
            Assert.Single(asked);
        });
    }

    [Fact]
    public void Testing_from_the_list_shows_the_result_in_the_status_line()
    {
        WithPage((page, _) =>
        {
            page.Grid.ClearSelection();
            Pump(page.TestSelectedAsync());
            Assert.Contains(UiText.Get("Cam_SelectOne"), page.StatusText, StringComparison.Ordinal);

            page.SelectCameras([page.VisibleCameras.Single(c => c.Settings.Name == "Trụ sở — tầng 1").Id]);
            Pump(page.TestSelectedAsync());
            Assert.Contains("Kết nối được", page.StatusText, StringComparison.Ordinal);

            page.SelectCameras([page.VisibleCameras.Single(c => c.Settings.Name == "Cổng chính").Id]);
            Pump(page.TestSelectedAsync());
            Assert.Contains("Chưa rõ kết quả — dữ liệu mẫu", page.StatusText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Without_login_nothing_is_tested()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var session = new AdminSession(new FakeAuthService(), _errors);
            Assert.All(
                new[] { UiOperation.CameraAdd, UiOperation.CameraEdit, UiOperation.CameraDelete, UiOperation.CameraRestore, UiOperation.CameraTest, UiOperation.VmsServerManage, UiOperation.VmsCoreManage },
                o => Assert.False(session.Can(o)));
        });
    }

    // ───────────── Hộp Thêm / Sửa camera

    [Fact]
    public void Type_decides_which_fields_are_shown()
    {
        Sta.Run(() =>
        {
            using var dialog = NewEditor();
            void Check(CameraType type, params CameraField[] shown)
            {
                dialog.SelectType(type);
                foreach (var field in new[]
                {
                    CameraField.VmsServer, CameraField.VmsChannel, CameraField.Host, CameraField.Port, CameraField.Channel, CameraField.MainUrl, CameraField.SubUrl,
                    CameraField.Username, CameraField.Password,
                })
                {
                    Assert.True(shown.Contains(field) == dialog.IsShown(field), $"{type}: {field}");
                }
            }

            Check(CameraType.VmsPro, CameraField.VmsServer, CameraField.VmsChannel);
            Check(CameraType.Hikvision, CameraField.Host, CameraField.Port, CameraField.Channel, CameraField.Username, CameraField.Password);
            Check(CameraType.Uniview, CameraField.Host, CameraField.Port, CameraField.Username, CameraField.Password);
            Check(CameraType.UniviewNvr, CameraField.Host, CameraField.Port, CameraField.Channel, CameraField.Username, CameraField.Password);
            Check(CameraType.CustomRtsp, CameraField.MainUrl, CameraField.SubUrl, CameraField.Username, CameraField.Password);
        });
    }

    [Fact]
    public void Draft_follows_the_type()
    {
        Sta.Run(() =>
        {
            using var dialog = NewEditor(site: Guid.Empty);
            dialog.SelectType(CameraType.Dahua);
            dialog.SetText(CameraField.Name, "Sân");
            dialog.SetText(CameraField.Host, "10.0.0.5");
            dialog.SetText(CameraField.Username, "admin");
            Assert.Equal(new VendorConnection("10.0.0.5", 554, 1), dialog.Read().Connection);
            Assert.Equal(("Sân", CameraType.Dahua, "admin"), (dialog.Read().Name, dialog.Read().Type, dialog.Read().Username));
            Assert.Same(SecretChange.Keep, dialog.ReadSecret());
            dialog.SetText(CameraField.Password, "mk");
            Assert.Equal(SecretChange.Set("mk"), dialog.ReadSecret());

            dialog.SelectType(CameraType.VmsPro);
            Assert.Equal(new VmsProConnection(Server.Id, Guid.Empty), dialog.Read().Connection);   // chỉ có một máy chủ ⇒ chọn sẵn
            Assert.Equal(string.Empty, dialog.Read().Username);
            Assert.Same(SecretChange.Keep, dialog.ReadSecret());   // camera VMS Pro không mang mật khẩu riêng
        });
    }

    [Fact]
    public void Account_inside_a_pasted_link_moves_to_the_account_fields()
    {
        Sta.Run(() =>
        {
            CameraDraft? saved = null;
            SecretChange? secret = null;
            using var dialog = NewEditor(save: (_, _, draft, change) =>
            {
                (saved, secret) = (draft, change);
                return Task.FromResult(CameraWriteResult.Failure(CameraIssue.PermissionDenied));
            });
            dialog.SelectType(CameraType.CustomRtsp);
            dialog.SetText(CameraField.MainUrl, "rtsp://admin:p%40ss@10.0.0.6:554/live/main");
            dialog.SetText(CameraField.SubUrl, "rtsp://khac:abc@10.0.0.6/live/sub");
            Pump(dialog.SaveAsync());

            Assert.Equal("admin", saved!.Username);
            Assert.Equal(SecretChange.Set("p@ss"), secret);
            var custom = Assert.IsType<CustomRtspConnection>(saved.Connection);
            Assert.DoesNotContain("@", custom.MainUrl, StringComparison.Ordinal);
            // Link phụ mang tài khoản khác: không tự chọn bên nào, lõi sẽ báo lỗi ở ô link phụ
            Assert.Contains("khac", custom.SubUrl, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Picking_a_channel_fills_the_name_until_the_user_types_one()
    {
        Sta.Run(() =>
        {
            var channels = new[] { Choice("Cửa 1"), Choice("Cửa 2"), Choice("Đã có", VmsChannelAvailability.Added) };
            using var dialog = NewEditor(channels: _ => new VmsChannelList(channels));
            Pump(dialog.LoadChannelsAsync(false));
            Assert.Equal(3, dialog.Channels.VisibleCount);

            dialog.Channels.Pick(0);
            Assert.Equal("Cửa 1", dialog.Read().Name);
            dialog.Channels.Pick(1);
            Assert.Equal("Cửa 2", dialog.Read().Name);
            dialog.Channels.Pick(2);   // đã thêm ⇒ không chọn được
            Assert.Equal(channels[1].ChannelId, dialog.Channels.SelectedId);

            dialog.SetText(CameraField.Name, "Tên của tôi");
            dialog.Channels.Pick(0);
            Assert.Equal("Tên của tôi", dialog.Read().Name);
            Assert.Equal(new VmsProConnection(Server.Id, channels[0].ChannelId), dialog.Read().Connection);
        });
    }

    [Fact]
    public void Editing_keeps_its_own_channel_even_when_the_vms_does_not_answer()
    {
        Sta.Run(() =>
        {
            var channel = Guid.NewGuid();
            var camera = VmsCamera(channel);
            VmsChannelList? answer = new([], CameraStatusReason.VmsUnreachable);
            using var dialog = NewEditor(camera, channels: _ => answer);
            Pump(dialog.LoadChannelsAsync(false));

            Assert.Equal(camera.Settings, dialog.Read());
            Assert.Contains(UiText.Get("CamReason_VmsUnreachable"), dialog.Channels.StatusText, StringComparison.Ordinal);
            Assert.Contains(UiText.Get("Vms_KeepsChannel"), dialog.Channels.StatusText, StringComparison.Ordinal);
            Assert.False(dialog.IsDirty);

            // Kênh của chính camera này vẫn chọn lại được
            answer = new VmsChannelList([Choice("A") with { ChannelId = channel, Availability = VmsChannelAvailability.Added, CameraId = camera.Id }, Choice("B")]);
            Pump(dialog.LoadChannelsAsync(true));
            dialog.Channels.Pick(1);
            Assert.True(dialog.IsDirty);
            dialog.Channels.Pick(0);
            Assert.Equal(channel, dialog.Channels.SelectedId);
        });
    }

    [Fact]
    public void A_late_channel_answer_of_another_request_is_ignored()
    {
        Sta.Run(() =>
        {
            var slow = new TaskCompletionSource<VmsChannelList>();
            var calls = 0;
            using var dialog = NewEditor(channelsAsync: _ => ++calls == 1 ? slow.Task : Task.FromResult(new VmsChannelList([Choice("Mới")])));
            var first = dialog.LoadChannelsAsync(false);
            Pump(dialog.LoadChannelsAsync(true));
            slow.SetResult(new VmsChannelList([Choice("Cũ 1"), Choice("Cũ 2")]));
            Pump(first);

            Assert.Equal(1, dialog.Channels.VisibleCount);
        });
    }

    [Fact]
    public void Save_problems_stay_in_the_dialog_and_login_cancel_does_nothing()
    {
        Sta.Run(() =>
        {
            CameraWriteResult? answer = CameraWriteResult.Failure(CameraIssue.HostInvalid, CameraField.Host);
            using var dialog = NewEditor(save: (_, _, _, _) => answer is null ? null : Task.FromResult(answer));
            dialog.SelectType(CameraType.Hikvision);
            Pump(dialog.SaveAsync());
            Assert.Equal("Địa chỉ: không phải địa chỉ hợp lệ", dialog.ProblemText);
            Assert.Equal(DialogResult.None, dialog.DialogResult);

            answer = null;
            Pump(dialog.SaveAsync());
            Assert.Equal(string.Empty, dialog.ProblemText);
            Assert.Equal(DialogResult.None, dialog.DialogResult);

            var id = Guid.NewGuid();
            answer = CameraWriteResult.Success([id]);
            Pump(dialog.SaveAsync());
            Assert.Equal([id], dialog.SavedIds);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
        });
    }

    [Fact]
    public void Test_result_is_shown_and_cleared_when_the_connection_changes()
    {
        Sta.Run(() =>
        {
            using var dialog = NewEditor(test: _ => new CameraTestResult(ConnectionTestOutcome.Failed, CameraStatusReason.StreamUnauthorized));
            dialog.SelectType(CameraType.Hikvision);
            Pump(dialog.TestAsync());
            Assert.Equal("Không kết nối được — camera từ chối tài khoản / mật khẩu", dialog.TestText);

            dialog.SetText(CameraField.Host, "10.0.0.9");
            Assert.Equal(string.Empty, dialog.TestText);
        });
    }

    // ───────────── Thêm nhiều kênh, sửa hàng loạt, máy chủ

    [Fact]
    public void Select_all_takes_new_channels_only_and_added_ones_cannot_be_ticked()
    {
        Sta.Run(() =>
        {
            var choices = new[]
            {
                Choice("Đã có", VmsChannelAvailability.Added), Choice("Mới 1"), Choice("Mới 2"), Choice("Trùng IP", VmsChannelAvailability.SameIpAsDirect),
                Choice("Mất", VmsChannelAvailability.MissingOnVms),
            };
            IReadOnlyList<CameraDraft>? sent = null;
            var answer = CameraWriteResult.Failure([(1, new CameraProblem(CameraIssue.DuplicateStream, CameraField.VmsChannel))]);
            using var dialog = new AddVmsChannelsDialog([Server], Server.Id, [], null,
                (_, _, _) => Task.FromResult(new VmsChannelList(choices)),
                drafts =>
                {
                    sent = drafts;
                    return Task.FromResult(answer);
                },
                _errors);
            Pump(dialog.LoadAsync(false));
            Assert.Equal(5, dialog.VisibleCount);
            Assert.False(dialog.CanAdd);

            dialog.SelectAllNew();
            Assert.Equal([choices[1].ChannelId, choices[2].ChannelId], dialog.Checked);
            dialog.Toggle(0);
            dialog.Toggle(4);
            Assert.Equal(2, dialog.Checked.Count);
            dialog.Toggle(3);
            Assert.Equal(3, dialog.Checked.Count);

            Pump(dialog.AddAsync());
            Assert.Equal(["Mới 1", "Mới 2", "Trùng IP"], sent!.Select(d => d.Name));
            Assert.All(sent!, d => Assert.Equal(CameraType.VmsPro, d.Type));
            Assert.Contains("Mới 2: Kênh VMS: đã có camera khác cùng luồng", AllTexts(dialog), StringComparison.Ordinal);
            Assert.True(dialog.CanAdd);
            Assert.Empty(dialog.SavedIds);

            var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
            answer = CameraWriteResult.Success(ids);
            Pump(dialog.AddAsync());
            Assert.Equal(ids, dialog.SavedIds);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
        });
    }

    [Fact]
    public void Failed_channel_list_shows_the_reason_and_adds_nothing()
    {
        Sta.Run(() =>
        {
            using var dialog = new AddVmsChannelsDialog([Server], Server.Id, [], null,
                (_, _, _) => Task.FromResult(new VmsChannelList([], CameraStatusReason.VmsLoginRefused)), _ => throw new InvalidOperationException(), _errors);
            Pump(dialog.LoadAsync(false));

            Assert.Contains(UiText.Get("CamReason_VmsLoginRefused"), dialog.SummaryText, StringComparison.Ordinal);
            Assert.False(dialog.CanAdd);
            Pump(dialog.AddAsync());
        });
    }

    [Fact]
    public void Bulk_edit_sends_only_the_ticked_fields()
    {
        Sta.Run(() =>
        {
            CameraPatch? sent = null;
            using var dialog = new CameraBulkEditDialog(2, 1, [], _ => "Cam", patch =>
            {
                sent = patch;
                return Task.FromResult(CameraWriteResult.Failure(CameraIssue.AccountNotApplicable, CameraField.Username));
            }, _errors);
            Pump(dialog.ApplyAsync());
            Assert.Null(sent);   // chưa tích gì

            dialog.Choose(null, false, null);
            Pump(dialog.ApplyAsync());
            Assert.Equal(new CameraPatch(Enabled: false), sent);

            dialog.Choose(null, null, ("admin", "mk"));
            Pump(dialog.ApplyAsync());
            Assert.Equal(new CameraPatch(Account: new CameraAccountChange("admin", SecretChange.Set("mk"))), sent);
            Assert.Contains("Cam: Tài khoản: camera VMS Pro không dùng tài khoản riêng", AllTexts(dialog), StringComparison.Ordinal);

            dialog.Choose(null, null, (string.Empty, string.Empty));
            Pump(dialog.ApplyAsync());
            Assert.Equal(new CameraAccountChange(string.Empty, SecretChange.Clear), sent!.Account);
        });
    }

    [Fact]
    public void Server_dialog_sends_the_password_once_and_shows_test_results()
    {
        Sta.Run(() =>
        {
            SecretChange? secret = null;
            var id = Guid.NewGuid();
            using var dialog = new VmsServerDialog(Server,
                (_, change) =>
                {
                    secret = change;
                    return Task.FromResult(CameraWriteResult.Success([id]));
                },
                (_, _, _) => Task.FromResult(new VmsServerTestResult(0, CameraStatusReason.VmsUnreachable)), _errors);
            Pump(dialog.TestAsync());
            Assert.Equal("Chưa kiểm được: không kết nối được máy chủ VMS", dialog.TestText);

            Pump(dialog.SaveAsync());
            Assert.Same(SecretChange.Keep, secret);
            Assert.Equal(id, dialog.SavedId);
        });
    }

    [Fact]
    public void Dialogs_show_translated_text_in_both_languages()
    {
        Sta.Run(() =>
        {
            var keys = UiText.AllKeys();
            UiText.ResetMissingKeys();
            foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
            {
                UiText.SetCulture(culture);
                var direct = new Camera(Guid.NewGuid(), 1, new CameraDraft("A", CameraType.CustomRtsp, new CustomRtspConnection("rtsp://10.0.0.1/a", null), "u", null, true, ""), true, false);
                var dialogs = new CameraDialogBase[]
                {
                    NewEditor(), NewEditor(direct), NewEditor(VmsCamera(Guid.NewGuid())),
                    new AddVmsChannelsDialog([Server], null, [], null, (_, _, _) => null, _ => null, _errors),
                    new CameraBulkEditDialog(3, 2, [], _ => string.Empty, _ => null, _errors),
                    new DeleteCamerasDialog(["A", "B", "C", "D", "E", "F"], _errors),
                    new VmsServerDialog(null, (_, _) => null, (_, _, _) => null, _errors),
                    new VmsServerDialog(Server, (_, _) => null, (_, _, _) => null, _errors),
                };
                foreach (var dialog in dialogs)
                {
                    using (dialog)
                    {
                        dialog.Localize();
                        AssertNoRawKeys(dialog, keys);
                    }
                }
            }

            Assert.Empty(UiText.MissingKeys);
        });
    }

    [Fact]
    public void Dialog_buttons_have_icons()
    {
        Sta.Run(() =>
        {
            using var editor = NewEditor();
            using var add = new AddVmsChannelsDialog([Server], null, [], null, (_, _, _) => null, _ => null, _errors);
            foreach (var dialog in new Form[] { editor, add })
            {
                Assert.All(Descendants(dialog).OfType<Button>(), b => Assert.NotNull(UiIcons.IconOf(b)));
            }
        });
    }

    // ───────────── Dùng chung

    private static readonly VmsServer Server =
        new(Guid.NewGuid(), 3, new VmsServerDraft("VMS", "10.1.1.1", 10243, "cms"), HasPassword: true, Deleted: false);

    private static Camera VmsCamera(Guid channel) => new(
        Guid.NewGuid(), 5, new CameraDraft("Kênh cũ", CameraType.VmsPro, new VmsProConnection(Server.Id, channel), string.Empty, null, true, "ghi chú"), false, false);

    private static VmsChannelChoice Choice(string name, VmsChannelAvailability availability = VmsChannelAvailability.New) => new(
        Guid.NewGuid(), name, "10.2.0.1", "H264", VmsChannelState.Recording, availability,
        availability is VmsChannelAvailability.Added or VmsChannelAvailability.MissingOnVms ? Guid.NewGuid() : null,
        availability == VmsChannelAvailability.SameIpAsDirect ? "Cổng" : null);

    private CameraEditorDialog NewEditor(
        Camera? editing = null,
        Guid? site = null,
        Func<Guid?, long, CameraDraft, SecretChange, Task<CameraWriteResult>?>? save = null,
        Func<CameraDraft, CameraTestResult>? test = null,
        Func<Guid, VmsChannelList>? channels = null,
        Func<Guid, Task<VmsChannelList>>? channelsAsync = null) =>
        new(editing, site, [], new CameraEditorActions(
            save ?? ((_, _, _, _) => null),
            (_, draft, _, _) => Task.FromResult(test?.Invoke(draft) ?? new CameraTestResult(ConnectionTestOutcome.Unknown)),
            () => [Server],
            (id, _, _) => channelsAsync?.Invoke(id) ?? Task.FromResult(channels?.Invoke(id) ?? new VmsChannelList([])),
            _ => null), _errors);

    private CamerasPage NewPage(DemoEnvironment demo, out AdminSession session)
    {
        session = new AdminSession(demo.Services.Auth, _errors);
        Pump(session.LoginAsync(DemoAdminAuthService.DemoLogin, DemoAdminAuthService.DemoPassword, CancellationToken.None));
        Assert.True(session.IsLoggedIn);
        var page = new CamerasPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
        page.Localize();
        return page;
    }

    /// <summary>Tab Máy chủ VMS Pro với hộp thoại thay: thêm máy chủ ⇒ lưu "VMS mới"; sửa ⇒ trả lại id; thêm kênh ⇒ ghi lại máy chủ, coi như thêm 3 camera.</summary>
    private void WithServersPanel(Action<VmsServersPanel, List<Guid>, Func<Guid>> action) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var session = new AdminSession(demo.Services.Auth, _errors);
        Pump(session.LoginAsync(DemoAdminAuthService.DemoLogin, DemoAdminAuthService.DemoPassword, CancellationToken.None));
        var opened = new List<Guid>();
        var saved = Guid.Empty;
        using var panel = new VmsServersPanel(
            new PageContext(demo.Services, session, new AdminGate(session), _ => { }),
            _ => session.CurrentUser,
            id =>
            {
                opened.Add(id);
                return 3;
            },
            (_, server) =>
            {
                if (server is not null)
                {
                    return server.Id;
                }

                var save = demo.Services.Cameras.SaveVmsServerAsync(
                    null, 0, new VmsServerDraft("VMS mới", "192.168.0.30", 10243, "cms"), SecretChange.Set("x"), session.CurrentUser!, CancellationToken.None);
                Pump(save);
                return saved = save.Result.Ids[0];
            });
        panel.Localize();
        panel.Reload(demo.Services.Cameras.GetCameras());
        action(panel, opened, () => saved);
    });

    private void WithPage(Action<CamerasPage, DemoEnvironment> action) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        using var page = NewPage(demo, out _);
        action(page, demo);
    });

    /// <summary>Danh mục mẫu với trạng thái sống đổi được (chỉ <see cref="LiveVersion"/> tăng).</summary>
    private sealed class LiveCatalog(ICameraCatalog inner) : ICameraCatalog
    {
        private readonly Dictionary<Guid, CameraStatus> _statuses = new(inner.GetStatuses());

        public string? SourceName => inner.SourceName;

        public bool IsLoaded => inner.IsLoaded;

        public long ConfigurationVersion => inner.ConfigurationVersion;

        public long LiveVersion { get; private set; } = 1;

        public void Set(Guid id, CameraStatus status)
        {
            _statuses[id] = status;
            LiveVersion++;
        }

        public IReadOnlyList<Camera> GetCameras() => inner.GetCameras();

        public IReadOnlyList<VmsServer> GetVmsServers() => inner.GetVmsServers();

        public IReadOnlyDictionary<Guid, CameraStatus> GetStatuses() => _statuses;

        public VmsCoreView GetCore() => inner.GetCore();

        public Task<CameraWriteResult> SaveCameraAsync(Guid? id, long expectedRevision, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
            inner.SaveCameraAsync(id, expectedRevision, draft, password, actor, cancellationToken);

        public Task<CameraWriteResult> AddCamerasAsync(IReadOnlyList<CameraDraft> drafts, AdminUser actor, CancellationToken cancellationToken) =>
            inner.AddCamerasAsync(drafts, actor, cancellationToken);

        public Task<CameraWriteResult> UpdateCamerasAsync(IReadOnlyList<Guid> ids, CameraPatch patch, AdminUser actor, CancellationToken cancellationToken) =>
            inner.UpdateCamerasAsync(ids, patch, actor, cancellationToken);

        public Task<CameraWriteResult> DeleteCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
            inner.DeleteCamerasAsync(ids, actor, cancellationToken);

        public Task<CameraWriteResult> RestoreCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
            inner.RestoreCamerasAsync(ids, actor, cancellationToken);

        public CameraImportPlan PreviewImport(IReadOnlyList<CameraImportRow> rows) => inner.PreviewImport(rows);

        public Task<CameraWriteResult> ApplyImportAsync(IReadOnlyList<CameraImportRow> rows, AdminUser actor, CancellationToken cancellationToken) =>
            inner.ApplyImportAsync(rows, actor, cancellationToken);

        public Task<CameraWriteResult> SaveVmsServerAsync(Guid? id, long expectedRevision, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
            inner.SaveVmsServerAsync(id, expectedRevision, draft, password, actor, cancellationToken);

        public Task<CameraWriteResult> DeleteVmsServerAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) =>
            inner.DeleteVmsServerAsync(id, actor, cancellationToken);

        public Task<VmsChannelList> GetVmsChannelsAsync(Guid serverId, bool refresh, AdminUser actor, CancellationToken cancellationToken) =>
            inner.GetVmsChannelsAsync(serverId, refresh, actor, cancellationToken);

        public Task<VmsServerTestResult> TestVmsServerAsync(Guid? id, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
            inner.TestVmsServerAsync(id, draft, password, actor, cancellationToken);

        public Task<CameraTestResult> TestCameraAsync(Guid? id, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
            inner.TestCameraAsync(id, draft, password, actor, cancellationToken);

        public string? GetViewUrl(Guid cameraId) => inner.GetViewUrl(cameraId);

        public Task<CameraWriteResult> SetCoreRtspPortAsync(int port, AdminUser actor, CancellationToken cancellationToken) =>
            inner.SetCoreRtspPortAsync(port, actor, cancellationToken);

        public Task<CameraWriteResult> RestartCoreAsync(AdminUser actor, CancellationToken cancellationToken) => inner.RestartCoreAsync(actor, cancellationToken);
    }

    private static void Pump(Task task)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!task.IsCompleted && DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        Assert.True(task.IsCompleted, "hết giờ chờ");
        task.GetAwaiter().GetResult();
    }

    private static string AllTexts(Control root) => string.Join('\n', Descendants(root).Select(c => c.Text));

    private static void AssertNoRawKeys(Control root, IReadOnlySet<string> keys)
    {
        foreach (var control in Descendants(root).Prepend(root))
        {
            Assert.False(keys.Contains(control.Text), $"{root.GetType().Name}: đang hiện khoá '{control.Text}'");
            if (control is DataGridView grid)
            {
                Assert.All(grid.Columns.Cast<DataGridViewColumn>(), c => Assert.False(keys.Contains(c.HeaderText), c.HeaderText));
            }

            if (control is ComboBox combo)
            {
                Assert.All(combo.Items.Cast<object>(), i => Assert.False(keys.Contains(i.ToString()!), i.ToString()));
            }
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}

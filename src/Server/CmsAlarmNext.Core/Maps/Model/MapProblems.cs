namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Mã lỗi bản đồ — giao diện đổi sang chữ "MapIssue_&lt;mã&gt;".</summary>
public enum MapIssue
{
    NameRequired,
    TextTooLong,

    /// <summary>Đã có bản đồ cùng tên trong cùng site và cùng bản đồ cha.</summary>
    NameDuplicate,

    SiteNotFound,
    ParentNotFound,

    /// <summary>Bản đồ cha là chính nó hoặc là bản đồ con của nó.</summary>
    ParentCycle,

    /// <summary>Không phải PNG / JPG / BMP, hoặc tệp hỏng.</summary>
    ImageUnsupported,

    /// <summary>Tệp ảnh lớn hơn <see cref="MapImageInfo.MaxBytes"/>.</summary>
    ImageTooLarge,

    /// <summary>Ảnh nhiều hơn <see cref="MapImageInfo.MaxPixels"/> điểm ảnh.</summary>
    ImageTooManyPixels,

    TooManyItems,
    ObjectInvalid,

    /// <summary>Đối tượng đã có trên bản đồ này.</summary>
    ObjectDuplicate,

    /// <summary>Kênh, camera hoặc bản đồ đích không có; hoặc đã xoá mà thêm mới.</summary>
    ObjectNotFound,

    PositionInvalid,

    /// <summary>Khoá icon không hợp lệ, hoặc icon tự thêm không còn.</summary>
    IconInvalid,

    IconSizeInvalid,
    LabelInvalid,

    /// <summary>Chỉ đầu vào có hàng rào.</summary>
    FenceNotAllowed,

    FencePointsInvalid,
    FenceWidthInvalid,

    /// <summary>Còn bản đồ con — chuyển hoặc xoá bản đồ con trước.</summary>
    HasChildren,

    /// <summary>Danh sách đổi thứ tự không phải các bản đồ cùng site, cùng cha, hoặc có bản đồ lặp.</summary>
    OrderInvalid,

    /// <summary>Icon tự thêm không phải PNG hoặc quá lớn.</summary>
    IconImageInvalid,

    TooManyIcons,
    NotFound,
    ModifiedElsewhere,
    PermissionDenied,

    /// <summary>Chưa đọc được danh mục — chưa cho ghi.</summary>
    SourceUnavailable,

    /// <summary>Bản đồ GIS chưa có khung mặc định.</summary>
    GeoViewRequired,

    /// <summary>Tâm ngoài ±85,05° / ±180°, hoặc mức phóng ngoài 2…20, hoặc mức phóng khi mở lớn hơn mức tối đa.</summary>
    GeoViewInvalid,

    /// <summary>Bản đồ GIS không có ảnh nền.</summary>
    GeoImageNotAllowed,

    /// <summary>Không đổi loại bản đồ (mặt bằng ↔ GIS) sau khi tạo.</summary>
    KindChangeNotAllowed,

    /// <summary>Mục Site chỉ đặt trên bản đồ GIS (GIS-04).</summary>
    SiteItemNotAllowed,

    /// <summary>Chỉ camera có hướng nhìn (MAP-07).</summary>
    CameraViewNotAllowed,

    /// <summary>Hướng ngoài 0–359° hoặc góc nhìn ngoài 10–180°.</summary>
    CameraViewInvalid,

    /// <summary>Địa chỉ Map Server không phải URL http / https hợp lệ (không tài khoản, query, fragment; ≤ 500 ký tự).</summary>
    TileUrlInvalid,
}

/// <summary>Trường để báo lỗi đúng ô (chữ "MapField_&lt;tên&gt;").</summary>
public enum MapField
{
    Name,
    Site,
    Parent,
    SortOrder,
    Note,
    Image,
    Items,
    Kind,

    /// <summary>Khung mặc định của bản đồ GIS.</summary>
    View,

    /// <summary>Địa chỉ Map Server (cấu hình nền GIS).</summary>
    TileServer,
}

/// <param name="Object">Mục bị lỗi; null khi lỗi của bản đồ.</param>
public sealed record MapProblem(MapIssue Issue, MapField? Field = null, MapObject? Object = null);

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Mật khẩu đọc từ bản mã.</summary>
public enum SecretState
{
    /// <summary>Không có mật khẩu.</summary>
    None,
    Available,

    /// <summary>Có bản mã nhưng không giải mã được — phải nhập lại, không được coi là trống.</summary>
    Undecryptable,
}

public readonly record struct SecretValue(SecretState State, string Value)
{
    public override string ToString() => State.ToString();
}

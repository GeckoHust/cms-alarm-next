using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Maps;

/// <summary>Tải dữ liệu ảnh nền từ PostgreSQL (MAP-02), từng ảnh một khi mở bản đồ.</summary>
public sealed class EfMapImageStore : IMapImageStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;

    public EfMapImageStore(DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
    }

    public async Task<MapImageContent?> LoadAsync(Guid imageId, CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var entity = await db.MapImages.AsNoTracking().SingleOrDefaultAsync(i => i.Id == imageId, cancellationToken).ConfigureAwait(false);
        return entity is null
            ? null
            : new MapImageContent(
                EfMapStore.ToInfo(new ImageRow(entity.Id, entity.Format, entity.Width, entity.Height, entity.ByteLength, entity.Sha256)), entity.Data);
    }
}

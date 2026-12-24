using DocGenerator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public partial class DocumentRepository
{
    /// <summary>قراءة توليد المستند: علاقات السياق اللازمة فقط، بلا شجرة Include العامة.</summary>
    public async Task<Document?> GetForGenerationAsync(int id, CancellationToken ct = default)
    {
        return await Db.Documents
            .Include(d => d.ApplicantPublicEntities)
                .ThenInclude(a => a.Registry)
            .Include(d => d.Guarantors)
            .Include(d => d.Heirs)
            .Include(d => d.Assets)
                .ThenInclude(a => a.Owners)
            .Include(d => d.Annexes)
            .Include(d => d.BaseNumbers)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
    }
}

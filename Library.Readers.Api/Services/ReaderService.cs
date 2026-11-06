using Library.Readers.Api.Contracts;
using Library.Readers.Api.Data;
using Library.Readers.Api.Models.DbModels;
using Library.Readers.Api.Models.Responses;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Library.Readers.Api.Services.Interface;

namespace Library.Readers.Api.Services
{
    public class ReaderService : IReaderService
    {
        private readonly ReadersDbContext _dbContext;
        private readonly ILogger<ReaderService> _logger;

        public ReaderService(
            ReadersDbContext dbContext,
            ILogger<ReaderService> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        public async Task<ReaderResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            var reader = await _dbContext.Readers
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            return reader is null ? null : ToResponse(reader);
        }

        public async Task<ReaderResponse> CreateAsync(
            CreateReaderRequest request,
            CancellationToken cancellationToken)
        {
            var fullName = request.FullName.Trim();

            if (fullName.Length < 2)
            {
                throw new ValidationException(
                    "Имя должно содержать минимум 2 символа без пробелов по краям.");
            }

            var reader = new Reader
            {
                FullName = fullName,
                Email = request.Email.Trim(),
                IsBlocked = false
            };

            reader.LibraryCardNumber = $"LIB-{reader.Id:N}";

            _dbContext.Readers.Add(reader);

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Создан читатель {ReaderId} с билетом {LibraryCardNumber}",
                reader.Id,
                reader.LibraryCardNumber);

            return ToResponse(reader);
        }

        private static ReaderResponse ToResponse(Reader reader)
        {
            return new ReaderResponse
            {
                Id = reader.Id,
                FullName = reader.FullName,
                Email = reader.Email,
                LibraryCardNumber = reader.LibraryCardNumber,
                IsBlocked = reader.IsBlocked,
                CreatedAtUtc = reader.CreatedAtUtc
            };
        }

        public async Task<ReaderResponse?> UpdateAsync(
    Guid id,
    UpdateReaderRequest request,
    CancellationToken cancellationToken)
        {
            var fullName = request.FullName.Trim();

            if (fullName.Length < 2)
            {
                throw new ValidationException(
                    "Имя должно содержать минимум 2 символа без пробелов по краям.");
            }

            var reader = await _dbContext.Readers
                .SingleOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (reader is null)
            {
                return null;
            }

            reader.FullName = fullName;
            reader.Email = request.Email.Trim();

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Обновлён профиль читателя {ReaderId}",
                reader.Id);

            return ToResponse(reader);
        }

        public async Task<PagedResponse<ReaderResponse>> GetListAsync(
    GetReadersRequest request,
    CancellationToken cancellationToken)
        {
            var query = _dbContext.Readers.AsNoTracking();

            if (request.IsBlocked.HasValue)
            {
                query = query.Where(
                    x => x.IsBlocked == request.IsBlocked.Value);
            }

            var search = request.Search?.Trim();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var normalizedSearch = search.ToLowerInvariant();

                query = query.Where(x =>
                    x.FullName.ToLower().Contains(normalizedSearch) ||
                    x.Email.ToLower().Contains(normalizedSearch) ||
                    x.LibraryCardNumber.ToLower().Contains(normalizedSearch));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var readers = await query
                .OrderByDescending(x => x.CreatedAtUtc)
                .ThenBy(x => x.Id)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResponse<ReaderResponse>
            {
                Items = readers.Select(ToResponse).ToList(),
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize
            };
        }

        public async Task<ReaderResponse?> SetBlockedAsync(
            Guid id,
            bool isBlocked,
            CancellationToken cancellationToken)
        {
            var reader = await _dbContext.Readers
                .SingleOrDefaultAsync(
                    x => x.Id == id,
                    cancellationToken);

            if (reader is null)
            {
                return null;
            }

            reader.IsBlocked = isBlocked;

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Изменена блокировка читателя {ReaderId}: {IsBlocked}",
                reader.Id,
                reader.IsBlocked);

            return ToResponse(reader);
        }
    }
}

using Library.Fines.Api.Contracts;
using Library.Fines.Api.Data;
using Library.Fines.Api.Models.DbModels;
using Library.Fines.Api.Models.Enums;
using Library.Fines.Api.Models.Responses;
using Library.Fines.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.ComponentModel.DataAnnotations;
using System.Net;

namespace Library.Fines.Api.Services
{
    public class FineService : IFineService
    {
        private readonly FinesDbContext _dbContext;
        private readonly HttpClient _readersClient;
        private readonly ILogger<FineService> _logger;

        public FineService(
            FinesDbContext dbContext,
            HttpClient readersClient,
            ILogger<FineService> logger)
        {
            _dbContext = dbContext;
            _readersClient = readersClient;
            _logger = logger;
        }

        public async Task<FineResponse> CreateAsync(
            CreateFineRequest request,
            CancellationToken cancellationToken)
        {
            Validator.ValidateObject(
                request,
                new ValidationContext(request),
                validateAllProperties: true);

            if (request.ReaderId == Guid.Empty || request.LoanId == Guid.Empty)
            {
                throw new ValidationException(
                    "Укажите идентификаторы читателя и выдачи.");
            }

            if (decimal.Round(request.Amount, 2) != request.Amount)
            {
                throw new ValidationException(
                    "Сумма должна содержать не более двух знаков после запятой.");
            }

            var reason = request.Reason.Trim();

            if (reason.Length < 3)
            {
                throw new ValidationException(
                    "Причина штрафа должна содержать минимум 3 символа.");
            }

            using var response = await _readersClient.GetAsync(
                $"api/readers/{request.ReaderId}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new ValidationException("Указанный читатель не существует.");
            }

            response.EnsureSuccessStatusCode();

            var fine = new Fine
            {
                ReaderId = request.ReaderId,
                LoanId = request.LoanId,
                Amount = request.Amount,
                Reason = reason
            };

            _dbContext.Fines.Add(fine);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
                when (exception.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_fines_LoanId"
                })
            {
                throw new ValidationException(
                    "Для этой выдачи штраф уже существует.");
            }

            _logger.LogInformation(
                "Создан штраф {FineId} для читателя {ReaderId}",
                fine.Id,
                fine.ReaderId);

            return ToResponse(fine);
        }

        public async Task<FineResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            var fine = await _dbContext.Fines
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            return fine is null ? null : ToResponse(fine);
        }

        public async Task<FineResponse?> CancelAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            var fine = await _dbContext.Fines
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (fine is null)
            {
                return null;
            }

            if (fine.Status == FineStatus.Paid)
            {
                throw new ValidationException(
                    "Оплаченный штраф нельзя отменить этой операцией.");
            }

            fine.Status = FineStatus.Cancelled;

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Отменён штраф {FineId}", fine.Id);

            return ToResponse(fine);
        }

        private static FineResponse ToResponse(Fine fine)
        {
            return new FineResponse
            {
                Id = fine.Id,
                ReaderId = fine.ReaderId,
                LoanId = fine.LoanId,
                Amount = fine.Amount,
                Reason = fine.Reason,
                Status = fine.Status.ToString(),
                CreatedAtUtc = fine.CreatedAtUtc
            };
        }

        public async Task<PagedResponse<FineResponse>> GetListAsync(
    GetFinesRequest request,
    CancellationToken cancellationToken)
        {
            Validator.ValidateObject(
                request,
                new ValidationContext(request),
                validateAllProperties: true);

            var query = _dbContext.Fines.AsNoTracking();

            if (request.ReaderId.HasValue)
            {
                query = query.Where(
                    x => x.ReaderId == request.ReaderId.Value);
            }

            if (request.Status.HasValue)
            {
                query = query.Where(
                    x => x.Status == request.Status.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var fines = await query
                .OrderByDescending(x => x.CreatedAtUtc)
                .ThenBy(x => x.Id)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .ToListAsync(cancellationToken);

            return new PagedResponse<FineResponse>
            {
                Items = fines.Select(ToResponse).ToList(),
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize
            };
        }

        public async Task<ReaderDebtResponse> GetReaderDebtAsync(
            Guid readerId,
            CancellationToken cancellationToken)
        {
            if (readerId == Guid.Empty)
            {
                throw new ValidationException(
                    "Укажите идентификатор читателя.");
            }

            var summary = await _dbContext.Fines
                .AsNoTracking()
                .Where(x =>
                    x.ReaderId == readerId &&
                    x.Status == FineStatus.Unpaid)
                .GroupBy(x => x.ReaderId)
                .Select(group => new
                {
                    Count = group.Count(),
                    Amount = group.Sum(x => x.Amount)
                })
                .SingleOrDefaultAsync(cancellationToken);

            return new ReaderDebtResponse
            {
                ReaderId = readerId,
                UnpaidCount = summary?.Count ?? 0,
                TotalAmount = summary?.Amount ?? 0m
            };
        }
    }
}

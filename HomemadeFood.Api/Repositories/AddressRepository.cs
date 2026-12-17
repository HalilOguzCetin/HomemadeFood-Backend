using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Interfaces;
using Microsoft.EntityFrameworkCore;
using HomemadeFood.Api.Infrastructure;
using MySqlConnector;

namespace HomemadeFood.Api.Repositories
{
    public class AddressRepository : IAddressRepository
    {
        private readonly AppDbContext _context;

        public async Task<T> InTransactionAsync<T>(int userId, Func<Task<T>> operation)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            try
            {
                // Lock the owner first, including when there are no addresses yet.
                await _context.Users.FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {userId} FOR UPDATE").AsNoTracking().ToListAsync();
                var result = await operation();
                await transaction.CommitAsync();
                return result;
            }
            catch (DbUpdateConcurrencyException) { throw new AddressConflictException(); }
            catch (Exception ex) when (IsConflict(ex)) { throw new AddressConflictException(); }
        }
        private static bool IsConflict(Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
                if (current is MySqlException { Number: 1062 or 1205 or 1213 }) return true;
            return false;
        }

        public AddressRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task AddAsync(Address address)
        {
            await _context.Addresses.AddAsync(address);
        }

        public async Task<List<Address>>
            GetByUserIdAsync(int userId)
        {
            return await _context.Addresses
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .OrderByDescending(x => x.IsDefault)
                .ThenByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public async Task<Address?>
            GetByIdAndUserIdAsync(
                int addressId,
                int userId)
        {
            return await _context.Addresses
                .FirstOrDefaultAsync(x =>
                    x.Id == addressId &&
                    x.UserId == userId);
        }
        public async Task<Address?>
    GetReplacementAddressAsync(
        int userId,
        int excludedAddressId)
        {
            return await _context.Addresses
                .Where(x =>
                    x.UserId == userId &&
                    x.Id != excludedAddressId)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<bool>
            HasAnyAddressAsync(int userId)
        {
            return await _context.Addresses
                .AnyAsync(x => x.UserId == userId);
        }

        public async Task ClearDefaultAddressesAsync(
            int userId,
            int? exceptAddressId = null)
        {
            var query = _context.Addresses
                .Where(x =>
                    x.UserId == userId &&
                    x.IsDefault);

            if (exceptAddressId.HasValue)
            {
                query = query.Where(x =>
                    x.Id != exceptAddressId.Value);
            }

            var defaultAddresses =
                await query.ToListAsync();

            foreach (var address in defaultAddresses)
            {
                address.IsDefault = false;
            }
        }

        public void Remove(Address address)
        {
            _context.Addresses.Remove(address);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}

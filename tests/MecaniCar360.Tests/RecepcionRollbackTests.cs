using System.Data;
using System.Data.Common;
using System.Reflection;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace MecaniCar360.Tests;

public class RecepcionRollbackTests
{
    [Fact]
    public async Task TransaccionCompletada_NoRepiteRollback_NiSustituyeErrorOriginal()
    {
        using var transaction = new Transaccion(completada: true);
        var original = new InvalidOperationException("Fallo inyectado");
        var propagada = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            try { throw original; }
            catch (Exception ex) { await RevertirAsync(transaction, ex); throw; }
        });
        Assert.Same(original, propagada);
        Assert.Equal(0, transaction.Reversiones);
    }

    [Fact]
    public async Task TransaccionActiva_RevierteUnaVez_SinCancelacion()
    {
        using var transaction = new Transaccion(completada: false);
        await RevertirAsync(transaction, new InvalidOperationException("Fallo original"));
        Assert.Equal(1, transaction.Reversiones);
        Assert.False(transaction.Token.CanBeCanceled);
    }

    [Fact]
    public async Task FalloDeRollback_ConservaAmbasExcepciones()
    {
        var original = new InvalidOperationException("Fallo original");
        var rollback = new InvalidOperationException("Fallo de rollback");
        using var transaction = new Transaccion(completada: false) { Error = rollback };
        var error = await Assert.ThrowsAsync<AggregateException>(() => RevertirAsync(transaction, original));
        Assert.Collection(error.InnerExceptions,
            ex => Assert.Same(original, ex), ex => Assert.Same(rollback, ex));
        Assert.Equal(1, transaction.Reversiones);
    }

    private static Task RevertirAsync(IDbContextTransaction transaction, Exception original) =>
        (Task)typeof(IngresoVehiculoService)
            .GetMethod("RevertirSiActivaAsync", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { transaction, original })!;

    private sealed class Transaccion(bool completada) : IDbContextTransaction, IInfrastructure<DbTransaction>
    {
        private readonly TransaccionDb db = new(completada);
        public DbTransaction Instance => db;
        public Guid TransactionId { get; } = Guid.NewGuid();
        public int Reversiones { get; private set; }
        public CancellationToken Token { get; private set; }
        public Exception? Error { get; init; }
        public void Commit() => throw new NotSupportedException();
        public Task CommitAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Rollback() => throw new NotSupportedException();
        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Reversiones++;
            Token = cancellationToken;
            return Error is null ? Task.CompletedTask : Task.FromException(Error);
        }
        public void Dispose() => db.Dispose();
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }

    private sealed class TransaccionDb(bool completada) : DbTransaction
    {
        // La conexion nunca se abre: no hay acceso a SQL Server.
        private readonly SqlConnection connection = new();
        public override IsolationLevel IsolationLevel => IsolationLevel.Serializable;
        protected override DbConnection? DbConnection => completada ? null : connection;
        public override void Commit() => throw new NotSupportedException();
        public override void Rollback() => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) connection.Dispose();
            base.Dispose(disposing);
        }
    }
}

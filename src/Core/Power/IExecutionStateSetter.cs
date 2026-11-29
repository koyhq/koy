namespace Koy.Core.Power;

/// <summary>
/// Sistemin uykuya dalmasını ve ekranın kapanmasını engelleme isteği (Windows'ta SetThreadExecutionState).
/// Durum iş parçacığı başınadır; uygulamalar bunu kendi içinde tek bir iş parçacığına bağlar.
/// </summary>
public interface IExecutionStateSetter : IDisposable
{
    /// <summary>true: uyku ve ekran kapanması engellenir. false: istek bırakılır. Aynı değerle tekrar çağrı zararsızdır.</summary>
    void Apply(bool required);
}

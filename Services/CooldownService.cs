using System.Collections.Concurrent;
using Discord.Interactions;
using Microsoft.Extensions.DependencyInjection;

namespace DBDPerkBot.Services;

/// <summary>
/// Захист від спаму "важкими" командами (ті, що малюють картинки або ходять у мережу):
/// не частіше одного разу на Cooldown:Seconds (за замовчуванням 5 с) для кожного користувача.
/// </summary>
public class CooldownService
{
    private readonly TimeSpan _interval;
    private readonly ConcurrentDictionary<ulong, DateTime> _lastUse = new();
    private readonly Func<DateTime> _now;

    public CooldownService(IConfiguration config) : this(config, () => DateTime.UtcNow) { }

    internal CooldownService(IConfiguration config, Func<DateTime> now)
    {
        _now = now;
        _interval = TimeSpan.FromSeconds(double.TryParse(config["Cooldown:Seconds"],
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 5);
    }

    /// <summary>true — можна виконувати (і час запам'ятовується); false — треба зачекати <paramref name="wait"/>.</summary>
    public bool TryUse(ulong userId, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;
        if (_interval <= TimeSpan.Zero)
            return true;

        var now = _now();
        while (true)
        {
            if (_lastUse.TryGetValue(userId, out var last))
            {
                var passed = now - last;
                if (passed < _interval)
                {
                    wait = _interval - passed;
                    return false;
                }
                if (_lastUse.TryUpdate(userId, now, last))
                    return true;
            }
            else if (_lastUse.TryAdd(userId, now))
            {
                return true;
            }
        }
    }
}

/// <summary>Атрибут для слеш-команд і кнопок: перевіряє <see cref="CooldownService"/>.</summary>
public class CooldownAttribute : PreconditionAttribute
{
    public override Task<PreconditionResult> CheckRequirementsAsync(IInteractionContext context, ICommandInfo commandInfo, IServiceProvider services)
    {
        var cooldown = services.GetRequiredService<CooldownService>();
        if (cooldown.TryUse(context.User.Id, out var wait))
            return Task.FromResult(PreconditionResult.FromSuccess());

        var users = services.GetRequiredService<UserSettingsService>();
        var loc = services.GetRequiredService<LocaleService>();
        var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        return Task.FromResult(PreconditionResult.FromError(loc.T(users.GetLang(context.User.Id), "Cooldown", seconds)));
    }
}

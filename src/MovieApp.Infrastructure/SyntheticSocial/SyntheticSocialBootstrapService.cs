using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Application.Abstractions.SyntheticSocial;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.Localization;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Users;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.SyntheticSocial;

public sealed class SyntheticSocialBootstrapService(
    ApplicationDbContext dbContext,
    IPasswordHasher passwordHasher,
    IOptions<SyntheticSocialOptions> options,
    ILogger<SyntheticSocialBootstrapService> logger) : ISyntheticSocialBootstrapService
{
    public async Task<SyntheticSocialBootstrapResult> EnsureBootstrapAsync(
        CancellationToken cancellationToken = default)
    {
        var opts = options.Value;
        var now = DateTime.UtcNow;
        var random = Random.Shared;

        var activeSeeds = SyntheticBotCatalog.All.Where(s => !s.IsLurker).Take(opts.ActiveBotTarget).ToList();
        var lurkerSeeds = SyntheticBotCatalog.All.Where(s => s.IsLurker).Take(opts.LurkerBotTarget).ToList();
        var seeds = activeSeeds.Concat(lurkerSeeds).ToList();

        var emails = seeds.Select(s => UserEmailNormalizer.Normalize(SyntheticBotCatalog.EmailForSlug(s.Slug))).ToList();
        var existingByEmail = await dbContext.Users
            .Where(u => emails.Contains(u.NormalizedEmail))
            .ToDictionaryAsync(u => u.NormalizedEmail, cancellationToken);

        var createdUsers = new List<(User User, SyntheticBotCatalog.BotSeed Seed)>();
        foreach (var seed in seeds)
        {
            var email = SyntheticBotCatalog.EmailForSlug(seed.Slug);
            var normalized = UserEmailNormalizer.Normalize(email);
            if (existingByEmail.TryGetValue(normalized, out var existing))
            {
                if (!existing.IsBot)
                {
                    existing.IsBot = true;
                }

                createdUsers.Add((existing, seed));
                continue;
            }

            var user = User.Create(
                Guid.NewGuid(),
                email,
                passwordHasher.HashPassword(Guid.NewGuid().ToString("N") + "Aa1!"),
                seed.DisplayName,
                now);
            user.UserName = seed.Slug;
            user.IsBot = true;
            user.MarkEmailVerified(now);
            var bio = SyntheticContentSnippetBank.PickBio(seed.Locale, random);
            user.UpdateProfile(
                seed.DisplayName,
                bio,
                null, null, null, null, null, null, null, null,
                now);
            dbContext.Users.Add(user);
            existingByEmail[normalized] = user;
            createdUsers.Add((user, seed));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var userIds = createdUsers.Select(x => x.User.Id).ToList();
        var existingPersonas = await dbContext.SyntheticSocialPersonas
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => p.UserId)
            .ToListAsync(cancellationToken);
        var personaSet = existingPersonas.ToHashSet();

        foreach (var (user, seed) in createdUsers)
        {
            if (personaSet.Contains(user.Id))
            {
                continue;
            }

            dbContext.SyntheticSocialPersonas.Add(SyntheticSocialPersona.Create(
                user.Id,
                SupportedContentLocales.Normalize(seed.Locale),
                seed.Tone,
                seed.RegisterBias,
                seed.GenreLane,
                seed.ActiveHourStartUtc,
                seed.ActiveHourEndUtc,
                seed.IsLurker,
                now));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // Cover posters from popular movies
        var posters = await dbContext.Movies.AsNoTracking()
            .Where(m => m.PosterPath != null && m.PosterPath != "")
            .OrderByDescending(m => m.VoteCount)
            .Select(m => m.PosterPath!)
            .Take(200)
            .ToListAsync(cancellationToken);

        if (posters.Count > 0)
        {
            foreach (var (user, seed) in createdUsers.Where(x => !x.Seed.IsLurker))
            {
                if (!string.IsNullOrWhiteSpace(user.ProfileCoverPosterPath))
                {
                    continue;
                }

                if (random.NextDouble() < 0.45)
                {
                    user.SetProfileCoverPosterPath(posters[random.Next(posters.Count)], now);
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var followEdges = await EnsureFollowGraphAsync(createdUsers, now, cancellationToken);
        var listsEnsured = await EnsureListsAsync(createdUsers, now, random, cancellationToken);

        var activeCount = createdUsers.Count(x => !x.Seed.IsLurker);
        var lurkerCount = createdUsers.Count(x => x.Seed.IsLurker);
        logger.LogInformation(
            "Synthetic social bootstrap ready. Active={Active} Lurkers={Lurkers} Follows={Follows} Lists={Lists}",
            activeCount,
            lurkerCount,
            followEdges,
            listsEnsured);

        return new SyntheticSocialBootstrapResult(activeCount, lurkerCount, followEdges, listsEnsured);
    }

    private async Task<int> EnsureFollowGraphAsync(
        List<(User User, SyntheticBotCatalog.BotSeed Seed)> bots,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var botIds = bots.Select(b => b.User.Id).ToList();
        var existingPairs = await dbContext.UserFollows.AsNoTracking()
            .Where(f => botIds.Contains(f.FollowerId) && botIds.Contains(f.FollowedUserId))
            .Select(f => new { f.FollowerId, f.FollowedUserId })
            .ToListAsync(cancellationToken);
        var pairSet = existingPairs
            .Select(p => (p.FollowerId, p.FollowedUserId))
            .ToHashSet();

        var created = 0;
        // Power-law: active bots get more followers from lurkers + peers.
        var actives = bots.Where(b => !b.Seed.IsLurker).Select(b => b.User).ToList();
        var lurkers = bots.Where(b => b.Seed.IsLurker).Select(b => b.User).ToList();
        if (actives.Count == 0)
        {
            return 0;
        }

        // Already seeded: do not re-roll random targets on every bootstrap.
        if (pairSet.Count >= actives.Count * 2)
        {
            return 0;
        }

        for (var i = 0; i < actives.Count; i++)
        {
            var target = actives[i];
            // Deterministic desired counts keep re-runs idempotent.
            var desired = i < actives.Count * 0.05 ? 55
                : i < actives.Count * 0.20 ? 25
                : i < actives.Count * 0.50 ? 10
                : 4;

            var current = pairSet.Count(p => p.FollowedUserId == target.Id);
            var need = Math.Max(0, desired - current);
            var pool = lurkers.Concat(actives.Where(a => a.Id != target.Id))
                .OrderBy(u => u.Id)
                .ToList();
            foreach (var follower in pool)
            {
                if (need <= 0)
                {
                    break;
                }

                var key = (follower.Id, target.Id);
                if (!pairSet.Add(key))
                {
                    continue;
                }

                dbContext.UserFollows.Add(UserFollow.Create(follower.Id, target.Id, followedUserIsPrivate: false, now));
                created++;
                need--;
            }
        }

        // Light mutual follows among first actives (stable pairing).
        for (var i = 0; i < Math.Min(20, actives.Count - 1); i++)
        {
            var a = actives[i];
            var b = actives[i + 1];
            if (pairSet.Add((a.Id, b.Id)))
            {
                dbContext.UserFollows.Add(UserFollow.Create(a.Id, b.Id, false, now));
                created++;
            }
        }

        if (created > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return created;
    }

    private async Task<int> EnsureListsAsync(
        List<(User User, SyntheticBotCatalog.BotSeed Seed)> bots,
        DateTime now,
        Random random,
        CancellationToken cancellationToken)
    {
        var ensured = 0;
        var actives = bots.Where(b => !b.Seed.IsLurker).ToList();
        foreach (var (user, seed) in actives)
        {
            var existingCount = await dbContext.Watchlists.CountAsync(w => w.UserId == user.Id, cancellationToken);
            if (existingCount > 0)
            {
                continue;
            }

            if (random.NextDouble() > 0.35)
            {
                continue;
            }

            var name = SyntheticContentSnippetBank.PickListName(seed.Locale, random);
            dbContext.Watchlists.Add(Watchlist.Create(user.Id, name, now));
            ensured++;
        }

        if (ensured > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return ensured;
    }
}

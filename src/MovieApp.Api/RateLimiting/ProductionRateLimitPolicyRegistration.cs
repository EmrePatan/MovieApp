using Microsoft.AspNetCore.RateLimiting;
using MovieApp.Infrastructure.Configuration;

namespace MovieApp.Api.RateLimiting;

internal static class ProductionRateLimitPolicyRegistration
{
    internal static void AddPolicies(RateLimiterOptions rateLimiterOptions, IConfiguration configuration)
    {
        var searchOptions = configuration
            .GetSection(SearchRateLimitOptions.SectionName)
            .Get<SearchRateLimitOptions>() ?? new SearchRateLimitOptions();

        var accountOptions = configuration
            .GetSection(AccountRateLimitOptions.SectionName)
            .Get<AccountRateLimitOptions>() ?? new AccountRateLimitOptions();

        var tvShowFollowOptions = configuration
            .GetSection(TvShowFollowRateLimitOptions.SectionName)
            .Get<TvShowFollowRateLimitOptions>() ?? new TvShowFollowRateLimitOptions();

        var reviewTranslationOptions = configuration
            .GetSection(ReviewTranslationRateLimitOptions.SectionName)
            .Get<ReviewTranslationRateLimitOptions>() ?? new ReviewTranslationRateLimitOptions();

        var dailyGuessOptions = configuration
            .GetSection(DailyGuessRateLimitOptions.SectionName)
            .Get<DailyGuessRateLimitOptions>() ?? new DailyGuessRateLimitOptions();

        rateLimiterOptions.AddPolicy(DailyGuessRateLimitPolicies.Read, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                DailyGuessRateLimitPolicies.Read,
                dailyGuessOptions.ReadPermitLimit,
                dailyGuessOptions.ReadWindowMinutes,
                DailyGuessPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(DailyGuessRateLimitPolicies.Guess, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                DailyGuessRateLimitPolicies.Guess,
                dailyGuessOptions.GuessPermitLimit,
                dailyGuessOptions.GuessWindowMinutes,
                DailyGuessPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(DailyGuessRateLimitPolicies.Search, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                DailyGuessRateLimitPolicies.Search,
                dailyGuessOptions.SearchPermitLimit,
                dailyGuessOptions.SearchWindowMinutes,
                DailyGuessPartitionKeyFactory.Create));

        var watchRoomOptions = configuration
            .GetSection(WatchRoomRateLimitOptions.SectionName)
            .Get<WatchRoomRateLimitOptions>() ?? new WatchRoomRateLimitOptions();

        void AddWatchRoomPolicy(
            string policyName,
            int permitLimit,
            int windowMinutes,
            Func<HttpContext, string> partitionKeyFactory) =>
            rateLimiterOptions.AddPolicy(policyName, httpContext =>
                DistributedRateLimitPolicyFactory.CreatePolicy(
                    httpContext,
                    policyName,
                    permitLimit,
                    windowMinutes,
                    partitionKeyFactory));

        AddWatchRoomPolicy(
            WatchRoomRateLimitPolicies.Create,
            watchRoomOptions.CreatePermitLimit,
            watchRoomOptions.CreateWindowMinutes,
            AccountPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            WatchRoomRateLimitPolicies.Start,
            watchRoomOptions.StartPermitLimit,
            watchRoomOptions.StartWindowMinutes,
            AccountPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            WatchRoomRateLimitPolicies.Read,
            watchRoomOptions.ReadPermitLimit,
            watchRoomOptions.ReadWindowMinutes,
            WatchRoomPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            WatchRoomRateLimitPolicies.Join,
            watchRoomOptions.JoinPermitLimit,
            watchRoomOptions.JoinWindowMinutes,
            WatchRoomPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            WatchRoomRateLimitPolicies.Vote,
            watchRoomOptions.VotePermitLimit,
            watchRoomOptions.VoteWindowMinutes,
            WatchRoomPartitionKeyFactory.Create);

        var inviteCodeOptions = configuration
            .GetSection(InviteCodeRateLimitOptions.SectionName)
            .Get<InviteCodeRateLimitOptions>() ?? new InviteCodeRateLimitOptions();

        AddWatchRoomPolicy(
            InviteCodeRateLimitPolicies.Create,
            inviteCodeOptions.CreatePermitLimit,
            inviteCodeOptions.CreateWindowMinutes,
            AccountPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            InviteCodeRateLimitPolicies.Claim,
            inviteCodeOptions.ClaimPermitLimit,
            inviteCodeOptions.ClaimWindowMinutes,
            AccountPartitionKeyFactory.Create);
        AddWatchRoomPolicy(
            InviteCodeRateLimitPolicies.Resolve,
            inviteCodeOptions.ResolvePermitLimit,
            inviteCodeOptions.ResolveWindowMinutes,
            context => $"{ClientIpResolver.GetClientIpAddress(context)}:{InviteCodeRateLimitPolicies.Resolve}");

        var awardLeagueOptions = configuration
            .GetSection(AwardLeagueRateLimitOptions.SectionName)
            .Get<AwardLeagueRateLimitOptions>() ?? new AwardLeagueRateLimitOptions();

        AddWatchRoomPolicy(
            AwardLeagueRateLimitPolicies.Read,
            awardLeagueOptions.ReadPermitLimit,
            awardLeagueOptions.ReadWindowMinutes,
            context => AwardLeaguePartition(context, AwardLeagueRateLimitPolicies.Read));
        AddWatchRoomPolicy(
            AwardLeagueRateLimitPolicies.Predict,
            awardLeagueOptions.PredictPermitLimit,
            awardLeagueOptions.PredictWindowMinutes,
            context => AwardLeaguePartition(context, AwardLeagueRateLimitPolicies.Predict));

        var publicProfileOptions = configuration
            .GetSection(PublicProfileRateLimitOptions.SectionName)
            .Get<PublicProfileRateLimitOptions>() ?? new PublicProfileRateLimitOptions();

        rateLimiterOptions.AddPolicy(PublicProfileRateLimitPolicies.Resolve, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                PublicProfileRateLimitPolicies.Resolve,
                publicProfileOptions.ResolvePermitLimit,
                publicProfileOptions.ResolveWindowMinutes,
                context => $"{ClientIpResolver.GetClientIpAddress(context)}:{PublicProfileRateLimitPolicies.Resolve}"));

        var shareIntakeOptions = configuration
            .GetSection(ShareIntakeRateLimitOptions.SectionName)
            .Get<ShareIntakeRateLimitOptions>() ?? new ShareIntakeRateLimitOptions();

        rateLimiterOptions.AddPolicy(ShareIntakeRateLimitPolicies.Resolve, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                ShareIntakeRateLimitPolicies.Resolve,
                shareIntakeOptions.ResolvePermitLimit,
                shareIntakeOptions.ResolveWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(SearchRateLimitPolicies.UnifiedSearch, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                SearchRateLimitPolicies.UnifiedSearch,
                searchOptions.UnifiedSearchPermitLimit,
                searchOptions.UnifiedSearchWindowMinutes,
                context => $"{ClientIpResolver.GetClientIpAddress(context)}:{SearchRateLimitPolicies.UnifiedSearch}"));

        rateLimiterOptions.AddPolicy(SearchRateLimitPolicies.MovieSearch, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                SearchRateLimitPolicies.MovieSearch,
                searchOptions.MovieSearchPermitLimit,
                searchOptions.MovieSearchWindowMinutes,
                context => $"{ClientIpResolver.GetClientIpAddress(context)}:{SearchRateLimitPolicies.MovieSearch}"));

        rateLimiterOptions.AddPolicy(SearchRateLimitPolicies.TvSearch, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                SearchRateLimitPolicies.TvSearch,
                searchOptions.TvSearchPermitLimit,
                searchOptions.TvSearchWindowMinutes,
                context => $"{ClientIpResolver.GetClientIpAddress(context)}:{SearchRateLimitPolicies.TvSearch}"));

        rateLimiterOptions.AddPolicy(SearchRateLimitPolicies.Autocomplete, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                SearchRateLimitPolicies.Autocomplete,
                searchOptions.AutocompletePermitLimit,
                searchOptions.AutocompleteWindowMinutes,
                context => $"{ClientIpResolver.GetClientIpAddress(context)}:{SearchRateLimitPolicies.Autocomplete}"));

        rateLimiterOptions.AddPolicy(AccountRateLimitPolicies.ChangePassword, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                AccountRateLimitPolicies.ChangePassword,
                accountOptions.PasswordChangePermitLimit,
                accountOptions.PasswordChangeWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(AccountRateLimitPolicies.ChangeEmail, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                AccountRateLimitPolicies.ChangeEmail,
                accountOptions.EmailChangePermitLimit,
                accountOptions.EmailChangeWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(AccountRateLimitPolicies.DeleteAccount, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                AccountRateLimitPolicies.DeleteAccount,
                accountOptions.AccountDeletionPermitLimit,
                accountOptions.AccountDeletionWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(AccountRateLimitPolicies.AvatarMutation, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                AccountRateLimitPolicies.AvatarMutation,
                accountOptions.AvatarMutationPermitLimit,
                accountOptions.AvatarMutationWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(AccountRateLimitPolicies.SocialWrite, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                AccountRateLimitPolicies.SocialWrite,
                accountOptions.SocialWritePermitLimit,
                accountOptions.SocialWriteWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(TvShowFollowRateLimitPolicies.Mutation, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                TvShowFollowRateLimitPolicies.Mutation,
                tvShowFollowOptions.MutationPermitLimit,
                tvShowFollowOptions.MutationWindowMinutes,
                AccountPartitionKeyFactory.Create));

        rateLimiterOptions.AddPolicy(ReviewTranslationRateLimitPolicies.Translation, httpContext =>
            DistributedRateLimitPolicyFactory.CreatePolicy(
                httpContext,
                ReviewTranslationRateLimitPolicies.Translation,
                reviewTranslationOptions.PermitLimit,
                reviewTranslationOptions.WindowMinutes,
                AccountPartitionKeyFactory.Create));
    }

    /// <summary>One bucket per account for the whole feature, not per URL: every category has its own path.</summary>
    private static string AwardLeaguePartition(HttpContext context, string policy)
    {
        var userId = context.User.FindFirst("sub")?.Value
            ?? context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return string.IsNullOrWhiteSpace(userId)
            ? $"ip:{ClientIpResolver.GetClientIpAddress(context)}:{policy}"
            : $"user:{userId}:{policy}";
    }
}

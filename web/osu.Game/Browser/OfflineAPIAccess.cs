using System;
using System.Threading.Tasks;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Browser;
using osu.Game.Configuration;
using osu.Game.Localisation;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Online.Notifications.WebSocket;
using osu.Game.Tests;

namespace osu.Game.Online.API
{
    /// <summary>
    /// Used for links to the website only.
    /// </summary>
    public class OfflineEndpointConfiguration : EndpointConfiguration
    {
        public OfflineEndpointConfiguration()
        {
            WebsiteUrl = APIUrl = "https://osu.ppy.sh";
        }
    }

    /// <summary>
    /// Stands in for upstream's connection to the osu! servers. Behaves as if the user is not logged in, and never sends them anything.
    /// Beatmaps come from <see cref="Mirrors"/> instead, but only once the user looks for them.
    /// </summary>
    public partial class OfflineAPIAccess : Component, IAPIProvider
    {
        private readonly OfflineUserState userState = new OfflineUserState();
        private readonly Bindable<string> username;

        public OfflineAPIAccess(OsuConfigManager config)
        {
            username = config.GetBindable<string>(OsuSetting.Username);

            // The name isn't used for logging in, but ends up as the creator of beatmaps and on scores.
            username.BindValueChanged(name =>
            {
                var user = new GuestUser();
                if (!string.IsNullOrWhiteSpace(name.NewValue))
                    user.Username = name.NewValue.Trim();
                userState.User.Value = user;
            }, true);
        }

        public ILocalUserState LocalUserState => userState;
        public IBindable<APIUser> LocalUser => userState.User;
        public INotificationsClient NotificationsClient { get; } = new DummyNotificationsClient();
        public IBindable<APIState> State { get; } = new Bindable<APIState>(APIState.Offline);
        public IBindable<LocalisableString?> UserFacingOutageMessage { get; } = new Bindable<LocalisableString?>();
        public EndpointConfiguration Endpoints { get; } = new OfflineEndpointConfiguration();

        public string ScoreProcessingNoticeUrl => string.Empty;
        public Language Language => Language.en;
        public string AccessToken => string.Empty;
        public Guid SessionIdentifier { get; } = Guid.NewGuid();
        public bool IsLoggedIn => false;
        public string ProvidedUsername => username.Value;
        public int APIVersion => 0;
        public Exception? LastLoginError => null;
        public SessionVerificationMethod? SessionVerificationMethod => null;

        public void Queue(APIRequest request) => _ = PerformAsync(request);

        public void Perform(APIRequest request) => _ = PerformAsync(request);

        public async Task PerformAsync(APIRequest request)
        {
            request.AttachAPI(this);

            try
            {
                switch (request)
                {
                    case SearchBeatmapSetsRequest search:
                        search.TriggerSuccess(await Mirrors.Search(search).ConfigureAwait(false));
                        break;

                    case ShowBeatmapSetRequest show:
                        show.TriggerSuccess(await Mirrors.GetBeatmapSet(show).ConfigureAwait(false));
                        break;

                    case DownloadBeatmapSetRequest download:
                        download.TriggerSuccess(await Mirrors.Download(download, progress => Schedule(() => download.SetProgress(progress))).ConfigureAwait(false));
                        break;

                    default:
                        request.Fail(new OperationCanceledException("Online features are not available."));
                        break;
                }
            }
            catch (Exception e)
            {
                // Does nothing if the request was cancelled, which is what makes it end up here.
                request.Fail(e);
            }
        }

        void IAPIProvider.Schedule(Action action) => Schedule(action);

        public void Login(string username, string password)
        {
        }

        public void AuthenticateSecondFactor(string code)
        {
        }

        public void Logout()
        {
        }

        public IHubClientConnector? GetHubConnector(string clientName, string endpoint) => null;
        public IChatClient GetChatClient() => new TestChatClientConnector(this);
        public RegistrationRequest.RegistrationRequestErrors? CreateAccount(string email, string username, string password) => null;

        private class OfflineUserState : ILocalUserState
        {
            public Bindable<APIUser> User { get; } = new Bindable<APIUser>(new GuestUser());

            IBindable<APIUser> ILocalUserState.User => User;
            public IBindableList<APIRelation> Friends { get; } = new BindableList<APIRelation>();
            public IBindableList<APIRelation> Blocks { get; } = new BindableList<APIRelation>();
            public IBindableList<int> FavouriteBeatmapSets { get; } = new BindableList<int>();

            public void UpdateFriends()
            {
            }

            public void UpdateBlocks()
            {
            }

            public void UpdateFavouriteBeatmapSets()
            {
            }
        }
    }
}

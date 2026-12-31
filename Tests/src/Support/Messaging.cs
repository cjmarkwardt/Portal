namespace Markwardt.Portal.Tests;

/// <summary>
/// What tests of messages share: two or more accounts that write to each other.
/// </summary>
internal static class Messaging
{
    extension(TestPortal portal)
    {
        /// <summary>Makes an account and returns its identifier and a browser signed in as it.</summary>
        public async Task<(string Id, Browser Browser)> Person(string name)
        {
            string email = $"{name.ToLowerInvariant()}@example.test";
            string id = await portal.Account(email, name);
            return (id, await portal.SignedIn(email));
        }

        /// <summary>Sends a message, which may be refused.</summary>
        public Task<Reply> Write(Browser from, string to, string text, string? file = null)
            => from.Post($"{portal.Url}/_portal/messages/with/{to}", new SendMessageRequest { Text = text, Files = file is null ? [] : [file] });

        /// <summary>Reads the messages with another account.</summary>
        public Task<ConversationView> Conversation(Browser of, string with)
            => of.Read<ConversationView>($"{portal.Url}/_portal/messages/with/{with}");

        /// <summary>Uploads a file as the page does.</summary>
        public async Task<(HttpStatusCode Status, string Body)> Upload(Browser from, string to, string name, int bytes, string? address = null, bool own = true)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, $"{portal.Url}/_portal/messages/files?to={to}&name={Uri.EscapeDataString(name)}")
            {
                Content = new ByteArrayContent(new byte[bytes]),
            };
            request.Headers.ExpectContinue = true;
            if (own)
            {
                request.Headers.Add("X-Portal", "1");
                request.Headers.Add("Origin", portal.Url);
            }

            if (address is not null)
            {
                request.Headers.Add("CF-Connecting-IP", address);
            }

            (HttpStatusCode status, string body, _) = await from.Send(request);
            return (status, body);
        }

        /// <summary>Uploads one part of a file as the page does with a large one.</summary>
        public async Task<(HttpStatusCode Status, string Body)> Part(Browser from, string to, long offset, long size, byte[] part)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, $"{portal.Url}/_portal/messages/files?to={to}&name=big.bin&upload={new string('d', 32)}&offset={offset}&size={size}")
            {
                Content = new ByteArrayContent(part),
            };
            request.Headers.ExpectContinue = true;
            request.Headers.Add("X-Portal", "1");
            request.Headers.Add("Origin", portal.Url);
            (HttpStatusCode status, string body, _) = await from.Send(request);
            return (status, body);
        }

        /// <summary>Uploads a file, which must be taken, and returns its identifier.</summary>
        public async Task<string> Attach(Browser from, string to, string name = "notes.txt", int bytes = 100, string? address = null)
        {
            (HttpStatusCode status, string body) = await portal.Upload(from, to, name, bytes, address);
            Assert.True(status == HttpStatusCode.OK, body);
            return JsonSerializer.Deserialize<MessageFileRow>(body, JsonSerializerOptions.Web)!.Id;
        }

        /// <summary>Gets where a file of a message is on disk.</summary>
        public string Stored(string id)
            => portal.Services.GetRequiredService<IMessageFiles>().Path(id);
    }
}

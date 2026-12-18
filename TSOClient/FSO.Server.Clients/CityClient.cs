using FSO.Common.Utils;
using FSO.Server.Clients.Framework;
using FSO.Server.Protocol.CitySelector;
using RestSharp;

namespace FSO.Server.Clients
{
    public class ShardSelectorException : System.Exception
    {
        public string Code;
        public ShardSelectorException(string code, string message) : base(message) { Code = code; }
    }

    public class CityClient : AbstractHttpClient
    {
        public CityClient(string baseUrl) : base(baseUrl)
        {
        }

        public ShardSelectorServletResponse ShardSelectorServlet(ShardSelectorServletRequest input)
        {
            var client = Client();

            var request = new RestRequest("cityselector/app/ShardSelectorServlet")
                            .AddQueryParameter("shardName", input.ShardName)
                            .AddQueryParameter("avatarId", input.AvatarID);

            var response = client.Execute(request);
            if (response.StatusCode != System.Net.HttpStatusCode.OK)
            {
                throw new Exception("Unknown error during ShardSelectorServlet");
            }

            // sims-online: the server answers refusals (banned, maintenance...) with an
            // <Error-Message>; surface its code instead of failing to parse it silently.
            if (response.Content != null && response.Content.Contains("<Error-Message"))
            {
                var error = XMLUtils.Parse<XMLErrorMessage>(response.Content);
                throw new ShardSelectorException(error.Code, error.Message);
            }

            return XMLUtils.Parse<ShardSelectorServletResponse>(response.Content);
        }


        public InitialConnectServletResult InitialConnectServlet(InitialConnectServletRequest input)
        {
            var client = Client();

            var request = new RestRequest("cityselector/app/InitialConnectServlet")
                            .AddQueryParameter("ticket", input.Ticket)
                            .AddQueryParameter("version", input.Version);

            var response = client.Execute(request);
            if (response.StatusCode != System.Net.HttpStatusCode.OK)
            {
                throw new Exception("Unknown error during InitialConnectServlet");
            }

            return XMLUtils.Parse<InitialConnectServletResult>(response.Content);
        }

        public List<AvatarData> AvatarDataServlet()
        {
            var client = Client();

            var request = new RestRequest("cityselector/app/AvatarDataServlet");

            var response = client.Execute(request);
            if (response.StatusCode != System.Net.HttpStatusCode.OK)
            {
                throw new Exception("Unknown error during AvatarDataServlet");
            }

            var aotDummy = new XMLList<AvatarData>();
            List<AvatarData> result = (List<AvatarData>)XMLUtils.Parse<XMLList<AvatarData>>(response.Content);
            return result;
        }


        public List<ShardStatusItem> ShardStatus()
        {
            var client = Client();

            var request = new RestRequest("cityselector/shard-status.jsp");

            var response = client.Execute(request);
            if (response.StatusCode != System.Net.HttpStatusCode.OK)
            {
                throw new Exception("Unknown error during ShardStatus");
            }

            var aotDummy = new XMLList<ShardStatusItem>();
            List<ShardStatusItem> result = (List<ShardStatusItem>)XMLUtils.Parse<XMLList<ShardStatusItem>>(response.Content);
            return result;
        }
    }
}
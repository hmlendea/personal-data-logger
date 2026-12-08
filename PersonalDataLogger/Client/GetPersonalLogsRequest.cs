using NuciAPI.Requests;
using NuciSecurity.HMAC;

namespace PersonalDataLogger.Client
{
    public sealed class GetPersonalLogsRequest : NuciApiRequest
    {
        [HmacOrder(1)]
        public string Template { get; set; }

        [HmacOrder(2)]
        public int Count { get; set; } = 1;
    }
}

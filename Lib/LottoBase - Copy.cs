using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using SeleniumLottoDataApp.BusinessModels;
using SeleniumLottoDataApp.Dto;
using System.Collections;
using System.Text.Json;
using static SeleniumLottoDataApp.BusinessModels.Constants;

namespace SeleniumLottoDataApp.Lib
{

    public class LottoBase_2
    {
        //public RemoteWebDriver Driver { get; set; }
        public ChromeDriver Driver { get; set; }
        public LottoDbContext db { get; set; }

        public LottoBase_2(LottoDbContext _db)
        {
            db = _db;

            var chromeOptions = new ChromeOptions
            {
                //BinaryLocation = @"C:\Program Files\google\chrome\Application\chrome.exe",
            };

            chromeOptions.AddArguments("--start-maximized");
            
            chromeOptions.AddArgument(
                @"--user-data-dir=C:\ChromeAutomation\PlayNowProfile"
            );
            chromeOptions.AddUserProfilePreference(
                "profile.default_content_setting_values.geolocation",
                1
            );
            


            var chromeDriverService = ChromeDriverService.CreateDefaultService();
            chromeDriverService.HideCommandPromptWindow = true;    // This is to hidden the console.
            Driver = new ChromeDriver(chromeDriverService, chromeOptions, TimeSpan.FromMinutes(2));
            Driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromMinutes(2);
            Driver.Manage().Timeouts().PageLoad = TimeSpan.FromMinutes(2);

#if true
            // Grant geolocation permission first.
            Driver.ExecuteCdpCommand(
                "Browser.grantPermissions",
                new Dictionary<string, object>
                {
                    ["origin"] = "https://www.playnow.com",
                    ["permissions"] = new[] { "geolocation" }
                }
            );
#endif
            // Now navigate to PlayNow.
            Driver.Navigate().GoToUrl("https://www.playnow.com");
            var wait = new WebDriverWait(Driver, TimeSpan.FromSeconds(120));

            triggerEnableLocation();
#if false

            var enableLocationButton = wait.Until(d =>
            {
                var buttons = d.FindElements(
                    By.TagName("button")
                );

                return buttons.FirstOrDefault(b =>
                    b.Displayed &&
                    b.Enabled &&
                    b.Text.Contains(
                        "Enable location",
                        StringComparison.OrdinalIgnoreCase
                    )
                );
            });

            enableLocationButton.Click();
#endif


        }


        private static void CloseChromeResetTabAndSwitchToPlayNow(
            IWebDriver driver)
        {
            var wait = new WebDriverWait(
                driver,
                TimeSpan.FromSeconds(30)
            );

            wait.Until(d => d.WindowHandles.Count >= 1);

            foreach (var handle in driver.WindowHandles.ToList())
            {
                driver.SwitchTo().Window(handle);

                string url = driver.Url;

                Console.WriteLine("Chrome tab: " + url);

                if (url.StartsWith(
                    "chrome://settings/triggeredResetProfileSettings",
                    StringComparison.OrdinalIgnoreCase))
                {
                    driver.Close();

                    Console.WriteLine("Chrome reset-settings tab closed.");
                }
            }

            // Switch to the PlayNow tab.
            var playNowHandle = driver.WindowHandles.FirstOrDefault(handle =>
            {
                driver.SwitchTo().Window(handle);

                return driver.Url.Contains(
                    "playnow.com",
                    StringComparison.OrdinalIgnoreCase);
            });

            if (playNowHandle != null)
            {
                driver.SwitchTo().Window(playNowHandle);
                Console.WriteLine("Switched to PlayNow tab.");
            }
            else
            {
                throw new Exception("PlayNow tab was not found.");
            }
        }


        public void triggerEnableLocation()
        {
            

            var buttons = Driver.FindElements(By.ClassName("wl-bootstrap-button"));
            buttons.Last().Click();

            CloseChromeResetTabAndSwitchToPlayNow(Driver);

            Console.WriteLine("Enable location button clicked.");
            var permission = ((IJavaScriptExecutor)Driver)
            .ExecuteScript(@"
                return navigator.permissions
                    .query({name: 'geolocation'})
                    .then(p => p.state);
            ");

            Console.WriteLine("Geolocation permission: " + permission);

            //Thread.Sleep(5000);

            Driver.Manage().Timeouts().AsynchronousJavaScript =  TimeSpan.FromSeconds(120);

            try
            {
                var result = ((IJavaScriptExecutor)Driver)
                .ExecuteAsyncScript(@"
                    const callback = arguments[arguments.length - 1];

                    navigator.geolocation.getCurrentPosition(
                        position => {
                            callback({
                                status: 'SUCCESS',
                                latitude: position.coords.latitude,
                                longitude: position.coords.longitude,
                                accuracy: position.coords.accuracy
                            });
                        },
                        error => {
                            callback({
                                status: 'FAILED',
                                code: error.code,
                                message: error.message
                            });
                        },
                        {
                            enableHighAccuracy: false,
                            timeout: 20000,
                            maximumAge: 60000
                        }
                    );
                ");

                if (result is Dictionary<string, object> data)
                {
                    foreach (var item in data)
                    {
                        Console.WriteLine($"{item.Key}: {item.Value}");
                    }
                }
                else
                {
                    Console.WriteLine(result?.ToString() ?? "No result");
                }
            }
            catch (WebDriverTimeoutException ex)
            {
                Console.WriteLine("Selenium timeout: " + ex.Message);
            }
        }

        private async Task<IEnumerable<LottoTypeDto>> GetLottoTypesAsync(int lottoName)
        {
            // Define the base URL and API endpoint
            string apiUrl = $"http://api.lottotry.com/api/lottotypes?lottoName={lottoName}";

            // Create an instance of HttpClient
            using (HttpClient client = new HttpClient())
            {
                try
                {
                    // Send a GET request to the API endpoint
                    HttpResponseMessage response = await client.GetAsync(apiUrl);

                    // Ensure the response was successful (status code 200)
                    response.EnsureSuccessStatusCode();

                    // Read the response content as a string
                    string responseBody = await response.Content.ReadAsStringAsync();

                    // Deserialize the JSON response into IEnumerable<LottoTypeDto>
                    var lottoTypes = JsonSerializer.Deserialize<IEnumerable<LottoTypeDto>>(responseBody);

                    return lottoTypes.ToList();
                }
                catch (HttpRequestException e)
                {
                    // Handle any errors that occur during the request
                    Console.WriteLine($"Request error: {e.Message}");
                    return null;
                }
            }
        }


        internal async Task<int> CalculateProbability(LottoNames lottoName, int num)
        {
            // get range of this number in history
            var list = await GetLottoTypesAsync((int)lottoName);
            var sortedList = list.OrderByDescending(x => x.DrawDate);
            int probability = 0;


            List<NumberDto> numbers = new List<NumberDto>();
            foreach (var item in sortedList)
            {
                var n = item.Numbers.Where(x => x.Value == num).FirstOrDefault();
                if (n == null) continue;

                n.LottoName = item.LottoName;
                n.DrawNumber = item.DrawNumber;
                n.DrawDate = item.DrawDate;
                n.NumberRange = item.NumberRange;
                numbers.Add(n);
            }

            var hits = numbers.Where(x => x.IsHit == true).ToList();

            if (hits.Count == 0) return 0;

            if (hits.Count > 1 && (hits[0].NumberofDrawsWhenHit > Constants.COLD_POINT ||
                hits[1].NumberofDrawsWhenHit > Constants.COLD_POINT) &&
                numbers[0].Distance < Constants.NORMAL_RANGE &&
                numbers[0].Distance >= Constants.HOT_POINT) probability++;

            if (hits.Count > 1 && (hits[0].NumberofDrawsWhenHit > Constants.COLD_POINT &&
                hits[1].NumberofDrawsWhenHit > Constants.NORMAL_RANGE) &&
                numbers[0].Distance < Constants.NORMAL_RANGE &&
                numbers[0].Distance >= Constants.HOT_POINT - 2) probability++;

            if (hits[0].NumberofDrawsWhenHit > Constants.COLD_POINT &&
                numbers[0].Distance > Constants.NORMAL_RANGE) probability++;

            if (hits.Count > 1 && hits[0].DrawNumber == hits[1].DrawNumber + 1 &&
                numbers[0].Distance < Constants.NORMAL_RANGE) probability++;

            if (hits.Count > 1 && (hits[0].DrawNumber == hits[1].DrawNumber + 2 ||
                hits[0].DrawNumber == hits[1].DrawNumber + 3) &&
                numbers[0].IsHit == false &&
                numbers[0].Distance < Constants.NORMAL_RANGE) probability++;

            if (hits[0].Distance >= Constants.COLD_POINT &&
                numbers[0].Distance > Constants.NORMAL_RANGE) probability++;
            
            if (hits.Count > 1 && hits[1].NumberofDrawsWhenHit > Constants.COLD_POINT &&
                hits[0].DrawNumber < hits[1].DrawNumber + Constants.NORMAL_RANGE &&
                numbers[0].Distance < Constants.NORMAL_RANGE &&
                numbers[0].IsHit == false) probability++;

            if (hits.Count > 1 && hits[0].NumberofDrawsWhenHit == hits[1].NumberofDrawsWhenHit &&
                numbers[0].IsHit == false)
            {
                if(numbers[0].Distance + 1 == hits[0].NumberofDrawsWhenHit ||
                   numbers[0].Distance == hits[0].NumberofDrawsWhenHit)
                {
                    probability++;
                }
                else if (IsInRange(numbers[0].Distance, hits[0].NumberofDrawsWhenHit, Constants.NORMAL_RANGE))
                {
                    probability++;
                }
            }

            if (hits.Count > 3 && hits[0].NumberofDrawsWhenHit <= Constants.HOT_POINT &&
                hits[1].NumberofDrawsWhenHit <= Constants.HOT_POINT &&
                hits[2].NumberofDrawsWhenHit <= Constants.HOT_POINT &&
                hits[3].NumberofDrawsWhenHit <= Constants.NORMAL_RANGE &&
                numbers[0].IsHit == false) probability++;

            if (numbers[0].Distance + 1 == hits[0].NumberofDrawsWhenHit)
                probability++;


            if (numbers[0].Distance >= Constants.COLD_POINT &&
                hits[0].DrawNumber == hits[1].DrawNumber + 1)
                probability++;





            return probability;
        }

        private bool IsInRange(int num, int start, int end)
        {
            return num >= start && num <= end;
        }


        public void CloseDriver()
        {
            Driver.Quit();
        }

        internal virtual void InsertDb() { }
        public virtual void InsertDb(int drawNumber, string drawDate, string[] numbers) { }
        internal virtual void InsertLottTypeTable() { }



        public IDictionary DicDate = new Dictionary<string, string>  {
                    { "January","1" },
                    { "February","2" },
                    { "March","3" },
                    { "April","4" },
                    { "May","5" },
                    { "June","6" },
                    { "July","7" },
                    { "August","8" },
                    { "September","9" },
                    { "October","10" },
                    { "November","11" },
                    { "December","12" }
        };

        public IDictionary DicDateShort = new Dictionary<string, string>  {
                    { "Jan","1" },
                    { "Feb","2" },
                    { "Mar","3" },
                    { "Apr","4" },
                    { "May","5" },
                    { "Jun","6" },
                    { "Jul","7" },
                    { "Aug","8" },
                    { "Sep","9" },
                    { "Oct","10" },
                    { "Nov","11" },
                    { "Dec","12" }
        };

        public IDictionary DicDateShort2 = new Dictionary<string, string> {
                    { "JAN","1" },
                    { "FEB","2" },
                    { "MAR","3" },
                    { "APR","4" },
                    { "MAY","5" },
                    { "JUN","6" },
                    { "JUL","7" },
                    { "AUG","8" },
                    { "SEP","9" },
                    { "OCT","10" },
                    { "NOV","11" },
                    { "DEC","12" }
        };

        public IDictionary DicDateShort3 = new Dictionary<string, string> {
                    { "JAN","1" },
                    { "FEB","2" },
                    { "MAR","3" },
                    { "APR","4" },
                    { "MAY","5" },
                    { "JUN","6" },
                    { "JUL","7" },
                    { "AUG","8" },
                    { "SEPT","9" },
                    { "OCT","10" },
                    { "NOV","11" },
                    { "DEC","12" }
        };

    }
}

using Microsoft.AspNetCore.Mvc;
using RPMP.Models;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RPMP.Controllers
{
    public class ArxivException : Exception
    {
        public ArxivException(string message) : base(message)
        {
        }
    }

    public class ExploreController : Controller
    {
        private const int PageSize = 10;
        private const int MaxPage = 500;
        private const string SystemEmail = "arxiv@system.local";

        // A saved answer younger than this is used without asking arXiv again.
        private static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(30);

        // arXiv asks for at most one request every 3 seconds on a single connection.
        private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(3.2);
        private static readonly SemaphoreSlim ArxivGate = new SemaphoreSlim(1, 1);
        private static DateTime _lastArxivCall = DateTime.MinValue;

        // Topic buttons on the page: arXiv code and the label shown to users.
        private static readonly Dictionary<string, string> Topics = new Dictionary<string, string>
        {
            { "cs.AI", "Artificial Intelligence" },
            { "cs.LG", "Machine Learning" },
            { "cs.CL", "Language and NLP" },
            { "cs.CV", "Computer Vision" },
            { "cs.CR", "Cyber Security" },
            { "cs.DB", "Databases" },
            { "cs.DC", "Distributed and Cloud" },
            { "cs.SE", "Software Engineering" },
            { "cs.NI", "Networking and IoT" },
            { "cs.RO", "Robotics" },
            { "cs.IR", "Information Retrieval" },
            { "cs.HC", "Human-Computer Interaction" },
            { "stat.ML", "Statistics and ML" },
            { "eess.SP", "Signal Processing" },
            { "eess.SY", "Systems and Control" },
            { "math.OC", "Optimization" },
            { "physics.comp-ph", "Computational Physics" },
            { "q-bio.QM", "Quantitative Biology" }
        };

        private static readonly Regex ArxivIdPattern = new Regex(@"^(\d{4}\.\d{4,5}|[a-z\-]+(\.[A-Z]{2})?/\d{7})$");

        private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
        private static readonly XNamespace OpenSearch = "http://a9.com/-/spec/opensearch/1.1/";
        private static readonly XNamespace ArxivNs = "http://arxiv.org/schemas/atom";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IWebHostEnvironment _environment;
        private readonly PaperRepository _paperRepository;
        private readonly UserRepository _userRepository;
        private readonly ArxivRepository _arxivRepository;

        public ExploreController(
            IHttpClientFactory httpClientFactory,
            IWebHostEnvironment environment,
            PaperRepository paperRepository,
            UserRepository userRepository,
            ArxivRepository arxivRepository)
        {
            _httpClientFactory = httpClientFactory;
            _environment = environment;
            _paperRepository = paperRepository;
            _userRepository = userRepository;
            _arxivRepository = arxivRepository;
        }

        // ---------- the Explore page: opens instantly, no papers yet ----------

        public IActionResult Index(string query, string cat, string sort)
        {
            query = (query ?? "").Trim();
            cat = NormalizeCategory(cat);
            sort = NormalizeSort(query, sort);

            ViewBag.Query = query;
            ViewBag.Cat = cat;
            ViewBag.Sort = sort;
            ViewBag.Topics = Topics;

            return View();
        }

        // ---------- papers: the page asks for them here, one batch at a time ----------

        public async Task<IActionResult> Results(string query, string cat, string sort, int page)
        {
            if (page < 1 || page > MaxPage)
            {
                return Content("");
            }

            try
            {
                var result = await FetchPage(query, cat, sort, page);

                Response.Headers["X-Total-Results"] = result.Total.ToString();

                if (result.Items.Count == 0)
                {
                    return Content("");
                }

                return PartialView("_ExploreCards", result.Items);
            }
            catch (ArxivException ex)
            {
                Response.Headers["X-Error"] = ex.Message;
                return StatusCode(503);
            }
            catch (Exception)
            {
                Response.Headers["X-Error"] = "the answer from arXiv could not be read";
                return StatusCode(503);
            }
        }

        // ---------- open a paper inside the portal (saves it the first time) ----------

        [HttpPost]
        public async Task<IActionResult> Open(string id)
        {
            if (HttpContext.Session.GetString("UserId") == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (string.IsNullOrWhiteSpace(id) || !ArxivIdPattern.IsMatch(id))
            {
                return Fail("This paper id is not valid.");
            }

            string absUrl = "https://arxiv.org/abs/" + id;

            // Already saved earlier? Just open it.
            var existing = _arxivRepository.GetPaperIdsBySourceUrls(new List<string> { absUrl });
            if (existing.TryGetValue(absUrl, out int existingId))
            {
                return RedirectToAction("Details", "Paper", new { id = existingId });
            }

            // First look in the answers we already saved (no waiting), then ask arXiv.
            ExternalPaper paper = FindInCache(id);

            if (paper == null)
            {
                try
                {
                    XDocument doc = XDocument.Parse(await GetXml("https://export.arxiv.org/api/query?id_list=" + id));
                    XElement entry = doc.Descendants(Atom + "entry").FirstOrDefault();

                    if (entry != null)
                    {
                        paper = ParseEntry(entry);
                    }
                }
                catch (Exception)
                {
                }
            }

            if (paper == null || paper.AbsUrl != absUrl)
            {
                return Fail("Could not load this paper from arXiv right now. Please click it again in a few seconds.");
            }

            var importer = _userRepository.GetUserByEmail(SystemEmail);
            if (importer == null)
            {
                return Fail("The arXiv system account is missing. Run the SQL step that creates it.");
            }

            ResearchPaper newPaper = new ResearchPaper
            {
                Title = Truncate(paper.Title, 250),
                Abstract = string.IsNullOrWhiteSpace(paper.Summary) ? "No abstract available." : paper.Summary,
                AuthorId = importer.UserId,
                CategoryId = GetOrCreateCategory(MapCategory(paper.PrimaryCategory)),
                FilePath = paper.PdfUrl,
                SourceUrl = paper.AbsUrl,
                ExternalAuthors = Truncate(paper.Authors, 500)
            };

            try
            {
                _paperRepository.ImportExternalPaper(newPaper);
            }
            catch (Exception)
            {
                // If two people open it at the same moment, the second save is refused. We look it up below.
            }

            var created = _arxivRepository.GetPaperIdsBySourceUrls(new List<string> { absUrl });
            if (created.TryGetValue(absUrl, out int newId))
            {
                return RedirectToAction("Details", "Paper", new { id = newId });
            }

            return Fail("Could not add this paper to the portal. Please try again.");
        }

        // ---------- talking to arXiv ----------

        private async Task<(List<ExternalPaper> Items, int Total)> FetchPage(string query, string cat, string sort, int page)
        {
            query = (query ?? "").Trim();
            cat = NormalizeCategory(cat);
            sort = NormalizeSort(query, sort);

            int start = (page - 1) * PageSize;
            string sortBy = sort == "relevance" ? "relevance" : "submittedDate";

            string url = "https://export.arxiv.org/api/query?search_query=" + BuildSearchQuery(query, cat)
                       + "&start=" + start
                       + "&max_results=" + PageSize
                       + "&sortBy=" + sortBy
                       + "&sortOrder=descending";

            XDocument doc = XDocument.Parse(await GetXml(url));

            int total = 0;
            int.TryParse(doc.Root?.Element(OpenSearch + "totalResults")?.Value, out total);

            List<ExternalPaper> items = new List<ExternalPaper>();

            foreach (XElement entry in doc.Descendants(Atom + "entry"))
            {
                ExternalPaper paper = ParseEntry(entry);
                if (paper != null)
                {
                    items.Add(paper);
                }
            }

            // This lookup is never saved, so "In the portal" is always up to date.
            var saved = _arxivRepository.GetPaperIdsBySourceUrls(items.Select(i => i.AbsUrl).ToList());
            foreach (ExternalPaper item in items)
            {
                if (saved.TryGetValue(item.AbsUrl, out int localId))
                {
                    item.LocalPaperId = localId;
                }
            }

            return (items, total);
        }

        // Gives the answer for this address: a fresh saved copy, else live from arXiv,
        // else an older saved copy (better than showing an error).
        private async Task<string> GetXml(string url)
        {
            string path = CacheFile(url);
            bool hasSavedCopy = System.IO.File.Exists(path);

            if (hasSavedCopy && DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(path) < FreshFor)
            {
                return await System.IO.File.ReadAllTextAsync(path);
            }

            try
            {
                // With an older copy in hand, try once and fall back quickly. Without one, try up to 3 times.
                string xml = await DownloadFromArxiv(url, hasSavedCopy ? 1 : 3);
                await SaveCache(path, xml);
                return xml;
            }
            catch (ArxivException)
            {
                if (hasSavedCopy)
                {
                    return await System.IO.File.ReadAllTextAsync(path);
                }

                throw;
            }
        }

        // All arXiv calls go through one queue, at least 3.2 seconds apart.
        private async Task<string> DownloadFromArxiv(string url, int maxAttempts)
        {
            await ArxivGate.WaitAsync();

            try
            {
                string problem = "arXiv did not answer";

                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    TimeSpan wait = MinGap - (DateTime.UtcNow - _lastArxivCall);
                    if (wait > TimeSpan.Zero)
                    {
                        await Task.Delay(wait);
                    }

                    TimeSpan retryAfter = TimeSpan.Zero;

                    try
                    {
                        HttpClient client = _httpClientFactory.CreateClient();
                        client.Timeout = TimeSpan.FromSeconds(20);
                        client.DefaultRequestHeaders.UserAgent.ParseAdd("RPMP-College-Project/1.0");

                        using (HttpResponseMessage response = await client.GetAsync(url))
                        {
                            _lastArxivCall = DateTime.UtcNow;
                            int status = (int)response.StatusCode;

                            if (response.IsSuccessStatusCode)
                            {
                                string body = await response.Content.ReadAsStringAsync();

                                if (body.Contains("<feed"))
                                {
                                    return body;
                                }

                                problem = "arXiv sent an unexpected answer";
                            }
                            else
                            {
                                problem = status == 429
                                    ? "arXiv rate limit, too many requests"
                                    : "arXiv answered with error " + status;

                                // Errors like 400 or 404 will not get better by trying again.
                                if (status != 429 && status < 500)
                                {
                                    break;
                                }

                                if (response.Headers.RetryAfter?.Delta != null)
                                {
                                    retryAfter = response.Headers.RetryAfter.Delta.Value;
                                }
                            }
                        }
                    }
                    catch (TaskCanceledException)
                    {
                        _lastArxivCall = DateTime.UtcNow;
                        problem = "arXiv took too long to answer";
                    }
                    catch (HttpRequestException)
                    {
                        _lastArxivCall = DateTime.UtcNow;
                        problem = "could not connect to arXiv, check the internet or college network";
                    }

                    if (attempt < maxAttempts)
                    {
                        TimeSpan pause = retryAfter > TimeSpan.Zero ? retryAfter : TimeSpan.FromSeconds(4 * attempt);

                        if (pause > TimeSpan.FromSeconds(15))
                        {
                            pause = TimeSpan.FromSeconds(15);
                        }

                        await Task.Delay(pause);
                    }
                }

                throw new ArxivException(problem);
            }
            finally
            {
                ArxivGate.Release();
            }
        }

        // ---------- saved answers on disk (App_Data/arxiv-cache) ----------

        private string CacheFolder()
        {
            string folder = Path.Combine(_environment.ContentRootPath, "App_Data", "arxiv-cache");
            Directory.CreateDirectory(folder);
            return folder;
        }

        private string CacheFile(string url)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
            return Path.Combine(CacheFolder(), Convert.ToHexString(hash) + ".xml");
        }

        private static async Task SaveCache(string path, string xml)
        {
            try
            {
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await System.IO.File.WriteAllTextAsync(temp, xml);
                System.IO.File.Move(temp, path, true);
            }
            catch (Exception)
            {
                // Saving is only a bonus. If it fails, the page still works.
            }
        }

        // Looks for one paper in the answers we saved earlier, with no waiting.
        private ExternalPaper FindInCache(string id)
        {
            try
            {
                string marker = "/abs/" + id;

                foreach (string file in Directory.GetFiles(CacheFolder(), "*.xml").OrderByDescending(f => System.IO.File.GetLastWriteTimeUtc(f)))
                {
                    string text = System.IO.File.ReadAllText(file);

                    if (!text.Contains(marker))
                    {
                        continue;
                    }

                    XDocument doc = XDocument.Parse(text);

                    foreach (XElement entry in doc.Descendants(Atom + "entry"))
                    {
                        ExternalPaper paper = ParseEntry(entry);

                        if (paper != null && paper.ArxivId == id)
                        {
                            return paper;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        // ---------- building the search and reading the answer ----------

        private static string BuildSearchQuery(string query, string cat)
        {
            List<string> parts = new List<string>();

            if (cat.Length > 0)
            {
                parts.Add("cat:" + cat);
            }

            foreach (string word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                parts.Add("all:" + Uri.EscapeDataString(word));
            }

            if (parts.Count == 0)
            {
                // Nothing chosen: use the busiest areas.
                return "cat:cs.AI+OR+cat:cs.LG+OR+cat:cs.CL+OR+cat:cs.CV+OR+cat:cs.CR";
            }

            return string.Join("+AND+", parts);
        }

        private static ExternalPaper ParseEntry(XElement entry)
        {
            string rawId = Clean(entry.Element(Atom + "id")?.Value);
            int absIndex = rawId.IndexOf("/abs/", StringComparison.Ordinal);

            if (absIndex < 0 || rawId.Contains("/api/errors"))
            {
                return null;
            }

            // Remove the version number, so the same paper always has the same link.
            string id = Regex.Replace(rawId.Substring(absIndex + 5), @"v\d+$", "");

            string authors = string.Join(", ", entry.Elements(Atom + "author")
                .Select(a => Clean(a.Element(Atom + "name")?.Value))
                .Where(n => n.Length > 0));

            DateTime? published = null;
            if (DateTime.TryParse(entry.Element(Atom + "published")?.Value, out DateTime parsedDate))
            {
                published = parsedDate;
            }

            string primary = (string)entry.Element(ArxivNs + "primary_category")?.Attribute("term");

            return new ExternalPaper
            {
                ArxivId = id,
                Title = Clean(entry.Element(Atom + "title")?.Value),
                Authors = authors,
                Summary = Clean(entry.Element(Atom + "summary")?.Value),
                Published = published,
                PrimaryCategory = primary,
                AbsUrl = "https://arxiv.org/abs/" + id,
                PdfUrl = "https://arxiv.org/pdf/" + id
            };
        }

        // ---------- categories ----------

        // Turns an arXiv subject code into one of our portal categories.
        private static string MapCategory(string primary)
        {
            if (string.IsNullOrEmpty(primary))
            {
                return "Other Sciences";
            }

            if (primary.StartsWith("cs."))
            {
                return "Computer Science";
            }

            if (primary.StartsWith("stat."))
            {
                return "Data Science";
            }

            if (primary.StartsWith("math"))
            {
                return "Mathematics";
            }

            if (primary.StartsWith("eess."))
            {
                return "Electronics";
            }

            if (primary.StartsWith("q-bio"))
            {
                return "Biology";
            }

            if (primary.StartsWith("q-fin"))
            {
                return "Finance";
            }

            if (primary.StartsWith("econ."))
            {
                return "Economics";
            }

            if (primary.StartsWith("physics") || primary.StartsWith("astro-ph") || primary.StartsWith("cond-mat")
                || primary.StartsWith("hep-") || primary.StartsWith("quant-ph") || primary.StartsWith("gr-qc")
                || primary.StartsWith("nucl-") || primary.StartsWith("nlin"))
            {
                return "Physics";
            }

            return "Other Sciences";
        }

        // Finds the portal category by name, and creates it if it does not exist yet.
        private int GetOrCreateCategory(string name)
        {
            var categories = _paperRepository.GetAllCategories();
            var match = categories.FirstOrDefault(c => c.CategoryName.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                return match.CategoryId;
            }

            try
            {
                _paperRepository.AddCategory(name);
            }
            catch (Exception)
            {
            }

            categories = _paperRepository.GetAllCategories();
            match = categories.FirstOrDefault(c => c.CategoryName.Equals(name, StringComparison.OrdinalIgnoreCase));

            return match != null ? match.CategoryId : categories.First().CategoryId;
        }

        // ---------- small helpers ----------

        private static string NormalizeCategory(string cat)
        {
            return !string.IsNullOrEmpty(cat) && Topics.ContainsKey(cat) ? cat : "";
        }

        private static string NormalizeSort(string query, string sort)
        {
            if (!string.IsNullOrEmpty(query) && sort != "newest")
            {
                return "relevance";
            }

            return "newest";
        }

        private IActionResult Fail(string message)
        {
            TempData["Message"] = message;
            TempData["MessageType"] = "danger";
            return RedirectToAction("Index");
        }

        private static string Clean(string text)
        {
            return Regex.Replace(text ?? "", @"\s+", " ").Trim();
        }

        private static string Truncate(string text, int maxLength)
        {
            if (text == null || text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength - 3) + "...";
        }
    }
}
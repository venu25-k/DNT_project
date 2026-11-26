using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using RPMP.Models;

namespace RPMP.Controllers
{
    public class HomeController : Controller
    {
        private readonly PaperRepository _paperRepository;
        private readonly EngagementRepository _engagementRepository;

        public HomeController(PaperRepository paperRepository, EngagementRepository engagementRepository)
        {
            _paperRepository = paperRepository;
            _engagementRepository = engagementRepository;
        }

        public IActionResult Index()
        {
            var recent = _paperRepository.GetRecentApprovedPapers(3);
            _engagementRepository.FillStats(recent);

            ViewBag.Stats = _paperRepository.GetStats();
            ViewBag.RecentPapers = recent;
            ViewBag.MostViewed = _engagementRepository.GetMostViewed(3);
            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
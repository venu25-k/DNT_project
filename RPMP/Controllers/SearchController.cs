using Microsoft.AspNetCore.Mvc;

namespace RPMP.Controllers
{
    public class SearchController : Controller
    {
        private readonly PaperRepository _paperRepository;
        private readonly EngagementRepository _engagementRepository;

        public SearchController(PaperRepository paperRepository, EngagementRepository engagementRepository)
        {
            _paperRepository = paperRepository;
            _engagementRepository = engagementRepository;
        }

        public IActionResult Index(string searchTerm, int? categoryId)
        {
            var papers = _paperRepository.GetApprovedPapers(searchTerm, categoryId);
            _engagementRepository.FillStats(papers);

            ViewBag.SearchTerm = searchTerm;
            ViewBag.SelectedCategoryId = categoryId;
            ViewBag.Categories = _paperRepository.GetAllCategories();
            return View(papers);
        }
    }
}
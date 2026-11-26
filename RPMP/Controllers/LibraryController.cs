using Microsoft.AspNetCore.Mvc;

namespace RPMP.Controllers
{
    public class LibraryController : Controller
    {
        private readonly EngagementRepository _engagementRepository;

        public LibraryController(EngagementRepository engagementRepository)
        {
            _engagementRepository = engagementRepository;
        }

        public IActionResult Index()
        {
            string userIdText = HttpContext.Session.GetString("UserId");
            if (userIdText == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var papers = _engagementRepository.GetBookmarkedPapers(int.Parse(userIdText));
            return View(papers);
        }

        [HttpPost]
        public IActionResult Toggle(int paperId, string returnTo)
        {
            string userIdText = HttpContext.Session.GetString("UserId");
            if (userIdText == null)
            {
                return RedirectToAction("Login", "Account");
            }

            try
            {
                bool saved = _engagementRepository.ToggleBookmark(int.Parse(userIdText), paperId);
                TempData["Message"] = saved ? "Saved to your library." : "Removed from your library.";
                TempData["MessageType"] = "success";
            }
            catch (Exception)
            {
                TempData["Message"] = "Could not update your library.";
                TempData["MessageType"] = "danger";
            }

            if (returnTo == "library")
            {
                return RedirectToAction("Index");
            }

            return RedirectToAction("Details", "Paper", new { id = paperId });
        }
    }
}
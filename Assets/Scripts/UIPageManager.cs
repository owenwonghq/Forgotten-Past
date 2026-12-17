using System.Collections.Generic;
using UnityEngine;

public class UIPageManager : MonoBehaviour
{
    [Tooltip("Drag Page 1 through Page 7 panels here in order")]
    public List<GameObject> pages = new List<GameObject>();

    void Start()
    {
        ShowPage(0); // Start on Page 1 (Forgotten Past title)
    }

    public void ShowPage(int pageIndex)
    {
        if (pages == null || pages.Count == 0) return;

        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null)
                pages[i].SetActive(i == pageIndex);
        }
    }

    // Convenient helper to wire up any "Next" or "Continue" button
    public void NextPage()
    {
        if (pages == null || pages.Count == 0) return;

        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null && pages[i].activeSelf && i + 1 < pages.Count)
            {
                ShowPage(i + 1);
                return;
            }
        }
    }

    // New helper to wire up any "Back" or "Previous" button
    public void PreviousPage()
    {
        if (pages == null || pages.Count == 0) return;

        for (int i = 0; i < pages.Count; i++)
        {
            // Find which page is currently active
            if (pages[i] != null && pages[i].activeSelf)
            {
                // If there is a page before this one, show it
                if (i - 1 >= 0)
                {
                    ShowPage(i - 1);
                }
                return;
            }
        }
    }
}

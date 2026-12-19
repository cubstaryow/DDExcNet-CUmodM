using System;
using UnityEngine;

namespace CUCharacterLib
{
    /// <summary>Closes the character gallery with Escape / right mouse button.</summary>
    public sealed class CharacterGalleryHotkeys : MonoBehaviour
    {
        internal Action CloseRequested;

        private void Update()
        {
            if (!gameObject.activeInHierarchy) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                CloseRequested?.Invoke();
            }
        }
    }
}

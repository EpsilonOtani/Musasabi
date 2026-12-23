using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Musasabi
{
    /// <summary>選択中のボタンを弾ませる</summary>
    public sealed class ButtonFeel : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
    {
        public Graphic Body; public Color Normal = Palette.Cream, Lit = Palette.Accent; bool _on; float _k; Selectable _s;
        void Awake() => _s = GetComponent<Selectable>();
        public void OnSelect(BaseEventData e) { _on = true; AudioDirector.Play2D(Sfx.UiMove, .5f); }
        public void OnDeselect(BaseEventData e) => _on = false;
        public void OnPointerEnter(PointerEventData e) { if (_s && _s.interactable) _s.Select(); }
        void OnDisable() { _on = false; _k = 0; transform.localScale = Vector3.one; }
        void Update() { _k = Mathf.Lerp(_k, _on ? 1f : 0f, Ease.Damp(16f, Time.unscaledDeltaTime)); transform.localScale = Vector3.one * (1f + _k * .07f + (_on ? Mathf.Sin(Time.unscaledTime * 5f) * .008f : 0f)); if (Body) Body.color = Color.Lerp(Normal, Lit, _k).A(_s && !_s.interactable ? .45f : 1f); }
    }
}

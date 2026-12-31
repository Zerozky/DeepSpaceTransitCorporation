using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeepSpaceTransit;

// Dragging the little shop terminal moves it without opening the company.
// No input is captured outside the sign. No position is written to a save.
public sealed class TransitSignDrag : MonoBehaviour, IBeginDragHandler, IDragHandler
{
    private Vector2 offset;

    public void OnBeginDrag(PointerEventData e)
    {
        e.eligibleForClick = false;
        var sign = (RectTransform)transform;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)sign.parent,
            e.position, e.pressEventCamera, out var mouse)) offset = (Vector2)sign.localPosition - mouse;
    }

    public void OnDrag(PointerEventData e)
    {
        var sign = (RectTransform)transform;
        var parent = (RectTransform)sign.parent;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var mouse)) return;
        var half = sign.rect.size * (.5f * sign.localScale.x);
        var bounds = parent.rect;
        sign.localPosition = new Vector3(Mathf.Clamp(mouse.x + offset.x, bounds.xMin + half.x, bounds.xMax - half.x),
            Mathf.Clamp(mouse.y + offset.y, bounds.yMin + half.y, bounds.yMax - half.y), 0);
    }
}

public sealed partial class TransitPanel
{
    private RectTransform terminal;
    private float checkAt;
    private bool warned;

    private void RemoveTerminal()
    {
        if (terminal != null)
        {
            terminal.gameObject.SetActive(false);
            Destroy(terminal.gameObject);
            terminal = null;
        }
    }

    private void OnDestroy() => RemoveTerminal();

    private void ToggleOffice()
    {
        if (window != null) { Close(); return; }
        try
        {
            if (!GameAccount.Ready || PlayerStore.Instance.IsLoadingSave || ModHelper.IsOutsideStore()) return;
            SyncLanguage();
            Open();
        }
        catch (Exception ex) { Close(); log.Error(ex); }
    }

    private void SyncLanguage()
    {
        string code = ModHelper.GetCurrentLocale()?.Identifier.Code;
        if (code == null || !Words.Select(code)) return;
        RemoveTerminal();
        if (window != null) Close();
    }

    private void CheckTerminal()
    {
        if (Time.unscaledTime < checkAt) return;
        checkAt = Time.unscaledTime + .5f;
        try
        {
            SyncLanguage();
            bool active = !PlayerStore.Instance.IsLoadingSave && !ModHelper.IsOutsideStore();
            if (terminal != null)
            {
                if (terminal.gameObject.activeSelf != active) terminal.gameObject.SetActive(active);
                return;
            }
            if (!active || CustomUIManager.Instance == null) return;
            string layer = CustomUIManager.HasLayer(CustomUIManager.LAYER_REAR)
                ? CustomUIManager.LAYER_REAR : CustomUIManager.LAYER_PAPER;
            if (!CustomUIManager.HasLayer(layer)) return;
            var parent = CustomUIManager.Instance.GetLayerRoot(layer);
            if (parent != null && parent.rect.width > 0 && parent.rect.height > 0) DrawTerminal(parent);
        }
        catch (Exception ex)
        {
            RemoveTerminal();
            checkAt = Time.unscaledTime + 5;
            if (!warned) { log.Warning(ex.Message); warned = true; }
        }
    }

    private void DrawTerminal(RectTransform parent)
    {
        var old = board;
        var oldFont = font;
        try
        {
            board = parent;
            terminal = board = Place(Ledger.ModId + ".terminal", 0, 0, 158, 52);
            terminal.anchorMin = terminal.anchorMax = new Vector2(.76f, 1);
            terminal.anchoredPosition = new Vector2(0, -47);
            terminal.localScale = Vector3.one * Mathf.Min(1, parent.rect.width / 1000);
            var probe = Place("Font", 0, 0, 1, 1);
            var helper = CustomUIManager.Instance.BuildInto(probe, false).AddLabel("Home");
            font = helper.Last.Rect.GetComponentInChildren<TMP_Text>(true).font;
            probe.gameObject.SetActive(false);
            Destroy(probe.gameObject);
            var sign = Surface(0, 0, 158, 52, 0x14344B);
            Link(sign, ToggleOffice);
            terminal.gameObject.AddComponent<TransitSignDrag>();
            Box(9, 39, 48, 2, Teal);
            Picture(TransitArt.ShipStart + 5, 6, 10, 27);
            Label(63, 6, 89, 24, Tr("深空运输"), White, 16, TextAlignmentOptions.Midline);
            Label(63, 28, 89, 18, "HOME", Teal, 12, TextAlignmentOptions.Midline);
        }
        finally { board = old; font = oldFont; }
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

/// Ряд выбора значения: [<] значение [>].
/// Заменяет Dropdown в настройках. У Dropdown список вариантов рисуется
/// внутри ScrollRect с Mask, и подписи вариантов там не поддаются надёжной
/// стилизации: Unity красит подложку пунктов через ColorBlock и маска гасит
/// текст — в итоге надпись не видна. Здесь всё рисуется напрямую, тремя
/// объектами, поэтому значение читается гарантированно.
public class ChoiceRow : MonoBehaviour
{
    /// Текст текущего значения (белый, жирный, с чёрным контуром).
    public Text ValueLabel;
    public Button PrevButton;
    public Button NextButton;

    private string[] _options = new string[0];
    private int _index;

    /// Событие смены значения (индекс нового варианта).
    public event Action<int> ValueChanged;

    /// Текущий индекс, всегда в пределах массива.
    public int Index
    {
        get { return _index; }
        set { SetIndex(value, false); }
    }

    /// Текущее значение строкой ("" если вариантов нет).
    public string Current
    {
        get
        {
            return _options != null && _index >= 0 && _index < _options.Length
                ? _options[_index] : "";
        }
    }

    /// Привязывает контрол к уже созданным элементам и вешает обработчики.
    public void Assign(Text value, Button prev, Button next)
    {
        ValueLabel = value;
        PrevButton = prev;
        NextButton = next;

        if (PrevButton != null) PrevButton.onClick.AddListener(OnPrev);
        if (NextButton != null) NextButton.onClick.AddListener(OnNext);
        Refresh();
    }

    /// Задаёт варианты. Индекс приводится в пределы нового списка.
    public void SetOptions(string[] options)
    {
        _options = options ?? new string[0];
        SetIndex(_index, false);
    }

    /// Ставит индекс без события — используется для синхронизации с менеджером.
    public void SetIndex(int i, bool fire)
    {
        if (_options == null || _options.Length == 0) _index = 0;
        else
        {
            i %= _options.Length;
            if (i < 0) i += _options.Length;
            _index = i;
        }

        Refresh();
        if (fire && ValueChanged != null) ValueChanged(_index);
    }

    private void OnPrev() { Step(-1); }
    private void OnNext() { Step(1); }

    /// Переключение на соседний вариант с переходом через край списка.
    private void Step(int dir)
    {
        if (_options == null || _options.Length <= 1) return;
        SetIndex(_index + dir, true);
    }

    private void Refresh()
    {
        if (ValueLabel != null)
        {
            ValueLabel.text = Current;
            // Не даём подписи сжаться в нечитаемую полоску.
            ValueLabel.resizeTextForBestFit = false;
            ValueLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            ValueLabel.verticalOverflow = VerticalWrapMode.Overflow;
        }

        var many = _options != null && _options.Length > 1;
        if (PrevButton != null) PrevButton.interactable = many;
        if (NextButton != null) NextButton.interactable = many;
    }
}

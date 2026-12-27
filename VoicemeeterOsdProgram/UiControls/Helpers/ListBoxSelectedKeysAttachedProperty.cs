using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace VoicemeeterOsdProgram.UiControls.Helpers;

public class ListBoxSelectedKeysAttachedProperty
{
    public static readonly DependencyProperty SelectedKeysProperty =
        DependencyProperty.RegisterAttached("SelectedKeys", typeof(IList),
        typeof(ListBoxSelectedKeysAttachedProperty),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
        new PropertyChangedCallback(OnSelectedKeysChanged)));

    public static IList GetSelectedKeys(DependencyObject d)
    {
        return (IList)d.GetValue(SelectedKeysProperty);
    }

    public static void SetSelectedKeys(DependencyObject d, IList value)
    {
        d.SetValue(SelectedKeysProperty, value);
    }

    private static void OnSelectedKeysChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var lb = (ListBox)d;
        lb.SelectionChanged -= OnSelectionChangedKeys;
        try
        {
            lb.SelectedItems.Clear();
            if (e.NewValue is not IEnumerable newVals) return;

            var source = lb.Items.SourceCollection;
            if (source is null) return;

            Dictionary<object, object> sourceDict = new();
            foreach (var item in source)
            {
                var key = item?.GetType().GetProperty("Key")?.GetValue(item);
                if (key is not null) sourceDict.TryAdd(key, item);
            }

            foreach (var key in newVals)
            {
                if (key is not null && sourceDict.TryGetValue(key, out var item))
                    lb.SelectedItems.Add(item);
            }
        }
        finally
        {
            // Updating the view from the model must not feed back part of a selection.
            lb.SelectionChanged += OnSelectionChangedKeys;
        }
    }

    private static void OnSelectionChangedKeys(object sender, SelectionChangedEventArgs e)
    {
        var listbox = (ListBox)sender;
        List<object> modelSelectedItems = new();

        if (listbox.SelectedItems is not null)
        {
            foreach (var item in listbox.SelectedItems)
            {
                var key = item.GetType().GetProperty("Key")?.GetValue(item);
                if (key is null) continue;

                modelSelectedItems.Add(key);
            }
        }
        listbox.SetCurrentValue(SelectedKeysProperty, modelSelectedItems);
    }
}

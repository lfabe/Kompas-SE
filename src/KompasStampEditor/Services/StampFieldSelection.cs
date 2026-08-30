using KompasStampEditor.Models;

namespace KompasStampEditor.Services;

public static class StampFieldSelection
{
    public static bool? GetHeaderState(IEnumerable<StampFieldInput> fields)
    {
        var hasSelected = false;
        var hasUnselected = false;

        foreach (var field in fields)
        {
            hasSelected |= field.Apply;
            hasUnselected |= !field.Apply;
        }

        return hasSelected
            ? hasUnselected ? null : true
            : false;
    }

    public static void ToggleAll(IEnumerable<StampFieldInput> fields)
    {
        var fieldList = fields as IList<StampFieldInput> ?? fields.ToList();
        var apply = fieldList.Any(field => !field.Apply);

        foreach (var field in fieldList)
        {
            field.Apply = apply;
        }
    }
}

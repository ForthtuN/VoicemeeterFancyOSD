using AtgDev.Voicemeeter.Types;
using System;
using System.Collections.Generic;
using System.Text;
using VoicemeeterOsdProgram.Core.Types;
using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.Types;
using VoicemeeterOsdProgram.UiControls.OSD;
using VoicemeeterOsdProgram.UiControls.OSD.Strip;

namespace VoicemeeterOsdProgram.Factories;

public static partial class OsdContentFactory
{
    private static List<VoicemeeterParameterBase> m_vmParams;
    private static VoicemeeterProperties m_vmProperties;
    private static List<ButtonContainer> m_selButtons;

    public static void FillOsdWindow(ref OsdControl osd, ref VoicemeeterParameterBase[] vmParams, VoicemeeterType type)
    {
        m_vmProperties = new VoicemeeterProperties(type);
        m_vmParams = new();
        m_selButtons = new();

        osd.AllowAutoUpdateSeparators = false;

        AddHardwareInputs(osd);
        AddVirtualInputs(osd);
        AddPhysicalOutputs(osd);
        AddVirtualOutputs(osd);

        osd.UpdateSeparators();
        osd.AllowAutoUpdateSeparators = true;

        vmParams = m_vmParams.ToArray();
        m_vmParams.Clear();
        m_vmParams = null;
        m_selButtons = null;
        OptimizeParams(vmParams);
    }

    public static void InitChildElement(IOsdRootElement parent, IOsdChildElement element, StripElements type)
    {
        element.OsdParent = parent;
        element.IsAlwaysVisible = () =>
        {
            return IsAlwaysVisible(OptionsStorage.Osd, type);
        };
        element.IsNeverShow = () => OptionsStorage.Osd.NeverShowElements.Contains(type);

        if (parent is IOsdAnimatedElement p)
        {
            InitAnimatedElement(p);
        }
        if (element is IOsdAnimatedElement el)
        {
            InitAnimatedElement(el);
        }
    }

    private static bool IsAlwaysVisible(OsdOptions options, StripElements type) =>
        !options.NeverShowElements.Contains(type) && options.AlwaysShowElements.Contains(type);

    public static void InitAnimatedElement(IOsdAnimatedElement el)
    {
        el.IsAnimationsEnabled = () => OptionsStorage.Osd.AnimationsEnabled;
    }

    private static void AddVirtualOutputs(OsdControl osd)
    {
        for (int i = 0; i < m_vmProperties.virtOutputs; i++)
        {
            var stripIndex = m_vmProperties.hardOutputs + i;

            var strip = GetOutputStrip(stripIndex);
            var name = (m_vmProperties.virtOutputs == 1) ? "B" : $"B{i + 1}";
            strip.StripLabel.Text = name;

            MakeLabelParam(strip, stripIndex, name, StripType.Output);
            MakeFaderParam(strip, stripIndex, StripType.Output);
            InitChildElement(strip, strip.FaderCont, StripElements.Fader);

            osd.MainContent.Children.Add(strip);
        }
    }

    private static void AddPhysicalOutputs(OsdControl osd)
    {
        for (int i = 0; i < m_vmProperties.hardOutputs; i++)
        {
            var strip = GetOutputStrip(i);
            var name = (m_vmProperties.hardOutputs == 1) ? "A" : $"A{i + 1}";
            strip.StripLabel.Text = name;

            MakeLabelParam(strip, i, name, StripType.Output);
            MakeFaderParam(strip, i, StripType.Output);
            InitChildElement(strip, strip.FaderCont, StripElements.Fader);

            osd.MainContent.Children.Add(strip);
        }
    }

    private static void AddVirtualInputs(OsdControl osd)
    {
        for (int i = 0; i < m_vmProperties.virtInputs; i++)
        {
            var stripIndex = m_vmProperties.hardInputs + i;

            var strip = GetVirtualInputStrip(stripIndex);

            MakeLabelParam(strip, stripIndex, $"VirtIn{i + 1}", StripType.Input);
            MakeFaderParam(strip, stripIndex, StripType.Input);
            if (m_vmProperties.type != VoicemeeterType.Standard)
                MakeLimiterParam(strip, stripIndex);

            InitChildElement(strip, strip.FaderCont, StripElements.Fader);
            if (strip.LimiterCont.VmParameter is not null)
                InitChildElement(strip, strip.LimiterCont, StripElements.Limiter);

            osd.MainContent.Children.Add(strip);
        }
    }

    private static void AddHardwareInputs(OsdControl osd)
    {
        for (int i = 0; i < m_vmProperties.hardInputs; i++)
        {
            var strip = GetHardwareInputStrip(i);

            MakeLabelParam(strip, i, $"HardIn{i + 1}", StripType.Input);
            MakeFaderParam(strip, i, StripType.Input);
            if (m_vmProperties.type != VoicemeeterType.Standard)
                MakeLimiterParam(strip, i);

            InitChildElement(strip, strip.FaderCont, StripElements.Fader);
            if (strip.LimiterCont.VmParameter is not null)
                InitChildElement(strip, strip.LimiterCont, StripElements.Limiter);

            osd.MainContent.Children.Add(strip);
        }
    }

    private static StripControl GetOutputStrip(int stripIndex, VoicemeeterProperties? previewProperties = null,
        OsdOptions previewOptions = null, bool allControls = false)
    {
        var properties = previewProperties ?? m_vmProperties;
        var strip = new StripControl();

        var btn = StripButtonFactory.GetMonoWithReverse(strip);
        BindButton(BtnType.Mono, StripType.Output, btn, stripIndex, 0, previewOptions, allControls);
        strip.ControlBtnsContainer.Children.Add(btn);

        if (properties.type != VoicemeeterType.Standard)
        {
            btn = StripButtonFactory.GetEqOn(strip);
            BindButton(BtnType.EqOn, StripType.Output, btn, stripIndex, 0, previewOptions, allControls);
            strip.ControlBtnsContainer.Children.Add(btn);
        }

        btn = StripButtonFactory.GetMute(strip);
        BindButton(BtnType.Mute, StripType.Output, btn, stripIndex, 0, previewOptions, allControls);
        strip.ControlBtnsContainer.Children.Add(btn);

        switch (properties.type)
        {
            case VoicemeeterType.Potato:
            case VoicemeeterType.Potato64:
                btn = StripButtonFactory.GetSel(strip);
                BindButton(BtnType.Sel, StripType.Output, btn, stripIndex, 0, previewOptions, allControls);
                strip.AdditionalControlBtns.Children.Add(btn);
                break;
        }

        return strip;
    }

    private static StripControl GetInput(int stripIndex, VoicemeeterProperties? previewProperties = null,
        OsdOptions previewOptions = null, bool allControls = false)
    {
        var properties = previewProperties ?? m_vmProperties;
        var strip = new StripControl();

        var btn = StripButtonFactory.GetSolo(strip);
        BindButton(BtnType.Solo, StripType.Input, btn, stripIndex, 0, previewOptions, allControls);
        strip.ControlBtnsContainer.Children.Add(btn);

        btn = StripButtonFactory.GetMute(strip);
        BindButton(BtnType.Mute, StripType.Input, btn, stripIndex, 0, previewOptions, allControls);
        strip.ControlBtnsContainer.Children.Add(btn);

        // adding A1, A2, ... buttons
        for (int i = 0; i < properties.hardOutputs; i++)
        {
            var busIndex = i + 1;
            var name = (properties.hardOutputs == 1) ? "A" : $"A{busIndex}";
            var btnCont = StripButtonFactory.GetBusSelect(strip, name);
            BindButton(BtnType.A, StripType.Input, btnCont, stripIndex, busIndex, previewOptions, allControls);
            strip.BusBtnsContainer.Children.Add(btnCont);
        }

        // adding B1, B2, ... buttons
        for (int i = 0; i < properties.virtOutputs; i++)
        {
            var busIndex = i + 1;
            var name = (properties.virtOutputs == 1) ? "B" : $"B{busIndex}";
            var btnCont = StripButtonFactory.GetBusSelect(strip, name);
            BindButton(BtnType.B, StripType.Input, btnCont, stripIndex, busIndex, previewOptions, allControls);
            strip.BusBtnsContainer.Children.Add(btnCont);
        }

        return strip;
    }

    private static StripControl GetVirtualInputStrip(int stripIndex)
    {
        return GetInput(stripIndex);
    }

    private static StripControl GetHardwareInputStrip(int stripIndex, VoicemeeterProperties? previewProperties = null,
        OsdOptions previewOptions = null, bool allControls = false)
    {
        var strip = GetInput(stripIndex, previewProperties, previewOptions, allControls);
        var btn = StripButtonFactory.GetMono(strip);
        BindButton(BtnType.Mono, StripType.Input, btn, stripIndex, 0, previewOptions, allControls);
        strip.ControlBtnsContainer.Children.Insert(0, btn);
        return strip;
    }

    // Use the same strip construction as the real OSD; preview bindings are strictly
    // local and never create mixer parameters, subscribe to live values or write gain.
    private static void BindButton(BtnType btnType, StripType stripType, ButtonContainer button,
        int stripIndex, int busIndex, OsdOptions previewOptions, bool allControls)
    {
        if (previewOptions is null)
        {
            MakeButtonParam(btnType, stripType, button, stripIndex, busIndex);
            return;
        }
        StripElements? element = btnType switch
        {
            BtnType.Mono => StripElements.Mono, BtnType.Mute => StripElements.Mute,
            BtnType.Solo => StripElements.Solo, BtnType.EqOn => StripElements.EQ,
            BtnType.A or BtnType.B => StripElements.Buses, _ => null
        };
        button.IsAnimationsEnabled = () => false;
        button.Visibility = allControls || (element is StripElements type && IsAlwaysVisible(previewOptions, type))
            ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    internal static int GainPreviewCapacity(OsdOptions options, VoicemeeterType type)
    {
        if (options.NeverShowElements.Contains(StripElements.Fader)) return 0;
        var properties = new VoicemeeterProperties(type == VoicemeeterType.None ? VoicemeeterType.Banana : type);
        int total = properties.hardInputs + properties.virtInputs + properties.hardOutputs + properties.virtOutputs;
        int available = 0;
        for (int i = 0; i < total; i++)
            if (!options.IgnoreStripsIndexes.Contains((uint)i)) available++;
        return Math.Min(8, available);
    }

    internal static void FillGainPreview(OsdControl popup, VoicemeeterType type, int requestedCount, bool allControls = false)
    {
        var properties = new VoicemeeterProperties(type == VoicemeeterType.None ? VoicemeeterType.Banana : type);
        var options = popup.AppearanceOptions;
        popup.MainContent.Children.Clear();
        if (!allControls && options.NeverShowElements.Contains(StripElements.Fader)) return;
        double[] values = { -12, 0, 3, -6, -18, -3, -9, -15 };
        int inputs = properties.hardInputs + properties.virtInputs;
        int outputs = properties.hardOutputs + properties.virtOutputs;
        int count = Math.Clamp(requestedCount, 1, values.Length);
        // Prefer output channels for gain previews; then use actual input types.
        for (int i = 0; i < outputs + inputs && popup.MainContent.Children.Count < count; i++)
        {
            bool output = i < outputs;
            int index = output ? i : i - outputs;
            int runtimeIndex = output ? inputs + index : index;
            if (!allControls && options.IgnoreStripsIndexes.Contains((uint)runtimeIndex)) continue;
            bool hardwareInput = !output && index < properties.hardInputs;
            var strip = output ? GetOutputStrip(index, properties, options, allControls)
                : hardwareInput ? GetHardwareInputStrip(index, properties, options, allControls)
                : GetInput(index, properties, options, allControls);
            strip.IsAnimationsEnabled = () => false;
            strip.FaderCont.IsAnimationsEnabled = () => false;
            strip.LimiterCont.IsAnimationsEnabled = () => false;
            strip.StripLabel.Text = output
                ? index < properties.hardOutputs
                    ? properties.hardOutputs == 1 ? "A" : $"A{index + 1}"
                    : properties.virtOutputs == 1 ? "B" : $"B{index - properties.hardOutputs + 1}"
                : hardwareInput ? $"HardIn{index + 1}" : $"VirtIn{index - properties.hardInputs + 1}";
            strip.FaderCont.SetDisplayedValue(values[popup.MainContent.Children.Count], false);
            strip.LimiterCont.Visibility = !output && properties.type != VoicemeeterType.Standard &&
                (allControls || IsAlwaysVisible(options, StripElements.Limiter))
                    ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            popup.MainContent.Children.Add(strip);
        }
    }

    internal unsafe static void OptimizeParams(VoicemeeterParameterBase[] vmParams)
    {
        var paramNamesLen = 0;
        foreach (var p in vmParams)
        {
            paramNamesLen += p.Name.Length + 1;
        }

        VmParamsMemory.Allocate((nuint)paramNamesLen);
        var namesSequence = VmParamsMemory.ParamNamesBuffer;
        var paramIndex = 0;
        foreach (var p in vmParams)
        {
            var len = p.Name.Length;
            fixed (char* ch = p.Name)
            {
                Encoding.ASCII.GetBytes(ch, len, &namesSequence[paramIndex], len);
                namesSequence[paramIndex + len] = 0; // adding null character
            }
            var lenWithNull = len + 1;
            p.SetupNameBufferP(namesSequence, paramIndex, lenWithNull);
            paramIndex += lenWithNull;
        }
    }
}

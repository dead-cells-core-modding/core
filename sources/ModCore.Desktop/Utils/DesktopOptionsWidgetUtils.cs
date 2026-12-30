using ModCore.Abstractions;
using dc.h2d;
using dc.hl.types;
using dc.ui;
using HaxeProxy.Runtime;

namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop option widget constructors for the shared core.
    /// </summary>
    internal sealed class DesktopOptionsWidgetUtils : IOptionsWidgetUtils
    {
        /// <inheritdoc/>
        public OptionWidget AddSimpleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<int> offsetX, Flow? parentFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addSimpleWidget(mainStr, subStr, onVal, offsetX, parentFlow);
        }

        /// <inheritdoc/>
        public OptionWidget AddToggleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlFunc<bool> onVal,
            Ref<bool> defaultValue, Flow? parentFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addToggleWidget(mainStr, subStr, onVal, defaultValue, parentFlow);
        }

        /// <inheritdoc/>
        public OptionWidget AddRadioWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<bool> defaultValue, Flow? scrollerFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addRadioWidget(mainStr, subStr, onVal, defaultValue, scrollerFlow);
        }

        /// <inheritdoc/>
        public void AddRadioLangWidget( OptionsBase options, Flow? f, dc.String? label, dc.String? val, bool? disabled,
            dc.String? charset, string fileName, int lineNumber, string methodName )
        {
            options.addRadioLangWidget(f, label, val, disabled, charset);
        }

        /// <inheritdoc/>
        public void AddGamepadWidget( OptionsBase options, Flow? f, dc.String? str, int action, string fileName,
            int lineNumber, string methodName )
        {
            options.addGamepadWidget(f, str, action);
        }

        /// <inheritdoc/>
        public void AddKeyboardWidget( OptionsBase options, Flow? f, Mask? cbmp, dc.String? str, int action, string fileName,
            int lineNumber, string methodName )
        {
            options.addKeyboardWidget(f, cbmp, str, action);
        }

        /// <inheritdoc/>
        public OptionWidget AddSliderWidget( OptionsBase options, dc.String? str, HlAction<double> onUpdate,
            double defaultValue, Ref<double> step, Flow? parentFlow, Ref<bool> showPercent, Ref<bool> showRawValue,
            Ref<double> minValue, Ref<double> maxValue, dc.String? button, Ref<int> paddingLeft, string fileName,
            int lineNumber, string methodName )
        {
            return options.addSliderWidget(str, onUpdate, defaultValue, step, parentFlow, showPercent, showRawValue,
                minValue, maxValue, button, paddingLeft);
        }

        /// <inheritdoc/>
        public OptionWidget AddHSVColorWidget( OptionsBase options, dc.String? str, dc.String? subStr, HlFunc<bool> onVal,
            bool enabled, HlAction<int> onUpdate, int defaultValue, Flow? parentFlow, string fileName, int lineNumber,
            string methodName )
        {
            return options.addHSVColorWidget(str, subStr, onVal, enabled, onUpdate, defaultValue, parentFlow);
        }

        /// <inheritdoc/>
        public OptionWidget AddListWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction<int> onUpdate,
            int curEntry, int entryCount, ArrayObj? texts, Ref<int> offsetX, Flow? parentFlow, string fileName,
            int lineNumber, string methodName )
        {
            return options.addListWidget(mainStr, subStr, onUpdate, curEntry, entryCount, texts, offsetX, parentFlow);
        }

        /// <inheritdoc/>
        public void AddSliderWidgetStep_Int( OptionsBase options, dc.String? mainStr, ArrayBytes_Int? values, ArrayObj? labels,
            HlAction<int> onVal, int defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName )
        {
            throw new NotSupportedException("ui.OptionsBase.addSliderWidgetStep_Int is not available in the desktop game build.");
        }

        /// <inheritdoc/>
        public void AddSliderWidgetStep_Float( OptionsBase options, dc.String? mainStr, ArrayBytes_Float? values, ArrayObj? labels,
            HlAction<double> onVal, double defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName )
        {
            throw new NotSupportedException("ui.OptionsBase.addSliderWidgetStep_Float is not available in the desktop game build.");
        }
    }
}

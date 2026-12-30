using ModCore.Abstractions;
using dc.h2d;
using dc.hl.types;
using dc.ui;
using Hashlink.Marshaling;
using Hashlink.Proxy.Objects;
using Hashlink.Reflection.Members;
using Hashlink.Reflection.Types;
using Hashlink.Virtuals;
using HaxeProxy.Runtime;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile option widget constructors for the shared core.
    /// </summary>
    internal sealed class MobileOptionsWidgetUtils : IOptionsWidgetUtils
    {
        /// <inheritdoc/>
        public OptionWidget AddSimpleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<int> offsetX, Flow? parentFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addSimpleWidget(mainStr, subStr, null, onVal, offsetX, parentFlow,
                CreateWidgetPos("addSimpleWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public OptionWidget AddToggleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlFunc<bool> onVal,
            Ref<bool> defaultValue, Flow? parentFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addToggleWidget(mainStr, subStr, onVal, defaultValue, parentFlow,
                CreateWidgetPos("addToggleWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public OptionWidget AddRadioWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<bool> defaultValue, Flow? scrollerFlow, string fileName, int lineNumber, string methodName )
        {
            return options.addRadioWidget(mainStr, subStr, onVal, defaultValue, scrollerFlow,
                CreateWidgetPos("addRadioWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public void AddRadioLangWidget( OptionsBase options, Flow? f, dc.String? label, dc.String? val, bool? disabled,
            dc.String? charset, string fileName, int lineNumber, string methodName )
        {
            options.addRadioLangWidget(f, label, val, disabled, charset,
                CreateWidgetPos("addRadioLangWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public void AddGamepadWidget( OptionsBase options, Flow? f, dc.String? str, int action, string fileName,
            int lineNumber, string methodName )
        {
            options.addGamepadWidget(f, str, action,
                CreateWidgetPos("addGamepadWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public void AddKeyboardWidget( OptionsBase options, Flow? f, Mask? cbmp, dc.String? str, int action, string fileName,
            int lineNumber, string methodName )
        {
            options.addKeyboardWidget(f, cbmp, str, action,
                CreateWidgetPos("addKeyboardWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public OptionWidget AddSliderWidget( OptionsBase options, dc.String? str, HlAction<double> onUpdate,
            double defaultValue, Ref<double> step, Flow? parentFlow, Ref<bool> showPercent, Ref<bool> showRawValue,
            Ref<double> minValue, Ref<double> maxValue, dc.String? button, Ref<int> paddingLeft, string fileName,
            int lineNumber, string methodName )
        {
            return options.addSliderWidget(str, onUpdate, defaultValue, step, parentFlow, showPercent, showRawValue,
                minValue, maxValue, button, paddingLeft,
                CreateWidgetPos("addSliderWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public OptionWidget AddHSVColorWidget( OptionsBase options, dc.String? str, dc.String? subStr, HlFunc<bool> onVal,
            bool enabled, HlAction<int> onUpdate, int defaultValue, Flow? parentFlow, string fileName, int lineNumber,
            string methodName )
        {
            return options.addHSVColorWidget(str, subStr, onVal, enabled, onUpdate, defaultValue, parentFlow,
                CreateWidgetPos("addHSVColorWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public OptionWidget AddListWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction<int> onUpdate,
            int curEntry, int entryCount, ArrayObj? texts, Ref<int> offsetX, Flow? parentFlow, string fileName,
            int lineNumber, string methodName )
        {
            return options.addListWidget(mainStr, subStr, onUpdate, curEntry, entryCount, texts, offsetX, parentFlow,
                CreateWidgetPos("addListWidget", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public void AddSliderWidgetStep_Int( OptionsBase options, dc.String? mainStr, ArrayBytes_Int? values, ArrayObj? labels,
            HlAction<int> onVal, int defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName )
        {
            options.addSliderWidgetStep_Int(mainStr, values, labels, onVal, defaultValue, step, parentFlow, desc,
                offsetX, null, CreateWidgetPos("addSliderWidgetStep_Int", fileName, lineNumber, methodName));
        }

        /// <inheritdoc/>
        public void AddSliderWidgetStep_Float( OptionsBase options, dc.String? mainStr, ArrayBytes_Float? values, ArrayObj? labels,
            HlAction<double> onVal, double defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName )
        {
            options.addSliderWidgetStep_Float(mainStr, values, labels, onVal, defaultValue, step, parentFlow, desc,
                offsetX, null, CreateWidgetPos("addSliderWidgetStep_Float", fileName, lineNumber, methodName));
        }

        /// <summary>
        /// Builds the position structure that the mobile option widget constructors take as their last argument.
        /// </summary>
        private static virtual_className_customParams_fileName_lineNumber_methodName_ CreateWidgetPos(
            string methodName, string fileName, int lineNumber, string callerName )
        {
            var function = HashlinkMarshal.FindFunction("ui.OptionsBase", methodName);
            var posType = function.FuncType.ArgTypes[^1] as HashlinkVirtualType
                ?? throw new InvalidOperationException(
                    $"The last argument of ui.OptionsBase.{methodName} is not a position structure.");
            var pos = new HashlinkVirtual(posType);
            pos.SetFieldValue("className", string.Empty);
            pos.SetFieldValue("customParams", null);
            pos.SetFieldValue("fileName", fileName);
            pos.SetFieldValue("lineNumber", lineNumber);
            pos.SetFieldValue("methodName", callerName);
            return (virtual_className_customParams_fileName_lineNumber_methodName_)pos.AsHaxe();
        }
    }
}

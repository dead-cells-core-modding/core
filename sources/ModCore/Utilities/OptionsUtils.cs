using dc.h2d;
using dc.hl.types;
using dc.ui;
using HaxeProxy.Runtime;
using ModCore.Abstractions;
using System.Runtime.CompilerServices;

namespace ModCore.Utilities
{
    /// <summary>
    /// Provides build-aware helpers for the game's option widget constructors.
    /// </summary>
    /// <remarks>
    /// Game 3.5.17 added a trailing <c>haxe.PosInfos</c>-shaped argument to every
    /// <c>ui.OptionsBase.add*Widget</c> method, and two methods also gained extra
    /// parameters. The platform implementations live in <c>ModCore.Desktop</c> and
    /// <c>ModCore.Mobile</c>; these helpers select the one for the running build.
    /// </remarks>
    public static class OptionsUtils
    {
        extension( OptionsBase options )
        {
            /// <summary>
            /// Adds a simple option widget.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="subStr">The sub label.</param>
            /// <param name="onVal">The click callback.</param>
            /// <param name="offsetX">The horizontal offset.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddSimpleWidget( dc.String? mainStr, dc.String? subStr, HlAction onVal, Ref<int> offsetX, Flow? parentFlow,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddSimpleWidget(options, mainStr, subStr, onVal, offsetX, parentFlow,
                    fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a toggle option widget.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="subStr">The sub label.</param>
            /// <param name="onVal">Returns the new value when the widget changes.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddToggleWidget( dc.String? mainStr, dc.String? subStr, HlFunc<bool> onVal, Ref<bool> defaultValue, Flow? parentFlow,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddToggleWidget(options, mainStr, subStr, onVal, defaultValue, parentFlow,
                    fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a radio option widget.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="subStr">The sub label.</param>
            /// <param name="onVal">The click callback.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="scrollerFlow">The flow that receives the widget.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddRadioWidget( dc.String? mainStr, dc.String? subStr, HlAction onVal, Ref<bool> defaultValue, Flow? scrollerFlow,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddRadioWidget(options, mainStr, subStr, onVal, defaultValue, scrollerFlow,
                    fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a language selection radio widget.
            /// </summary>
            /// <param name="f">The flow that receives the widget.</param>
            /// <param name="label">The label.</param>
            /// <param name="val">The language value.</param>
            /// <param name="disabled">Whether the widget is disabled.</param>
            /// <param name="charset">The charset of the language.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            public void AddRadioLangWidget( Flow? f, dc.String? label, dc.String? val, bool? disabled, dc.String? charset,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                Platform.OptionsWidgetUtils.AddRadioLangWidget(options, f, label, val, disabled, charset,
                    fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a gamepad binding widget.
            /// </summary>
            /// <param name="f">The flow that receives the widget.</param>
            /// <param name="str">The label.</param>
            /// <param name="action">The action to bind.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            public void AddGamepadWidget( Flow? f, dc.String? str, int action,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                Platform.OptionsWidgetUtils.AddGamepadWidget(options, f, str, action, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a keyboard binding widget.
            /// </summary>
            /// <param name="f">The flow that receives the widget.</param>
            /// <param name="cbmp">The mask that clips the widget.</param>
            /// <param name="str">The label.</param>
            /// <param name="action">The action to bind.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            public void AddKeyboardWidget( Flow? f, Mask? cbmp, dc.String? str, int action,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                Platform.OptionsWidgetUtils.AddKeyboardWidget(options, f, cbmp, str, action, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a slider option widget.
            /// </summary>
            /// <param name="str">The label.</param>
            /// <param name="onUpdate">Called with the new value when the slider changes.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="step">The step size.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="showPercent">Whether to display the value as a percentage.</param>
            /// <param name="showRawValue">Whether to display the raw value.</param>
            /// <param name="minValue">The minimum value.</param>
            /// <param name="maxValue">The maximum value.</param>
            /// <param name="button">The optional button label.</param>
            /// <param name="paddingLeft">The left padding.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddSliderWidget( dc.String? str, HlAction<double> onUpdate, double defaultValue, Ref<double> step,
                Flow? parentFlow, Ref<bool> showPercent, Ref<bool> showRawValue, Ref<double> minValue, Ref<double> maxValue,
                dc.String? button, Ref<int> paddingLeft,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddSliderWidget(options, str, onUpdate, defaultValue, step, parentFlow,
                    showPercent, showRawValue, minValue, maxValue, button, paddingLeft, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds an HSV color picker widget.
            /// </summary>
            /// <param name="str">The main label.</param>
            /// <param name="subStr">The sub label.</param>
            /// <param name="onVal">Returns the current value.</param>
            /// <param name="enabled">Whether the widget is enabled.</param>
            /// <param name="onUpdate">Called with the new value when the color changes.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddHSVColorWidget( dc.String? str, dc.String? subStr, HlFunc<bool> onVal, bool enabled,
                HlAction<int> onUpdate, int defaultValue, Flow? parentFlow,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddHSVColorWidget(options, str, subStr, onVal, enabled, onUpdate, defaultValue,
                    parentFlow, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a list option widget.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="subStr">The sub label.</param>
            /// <param name="onUpdate">Called with the selected index when the selection changes.</param>
            /// <param name="curEntry">The initial selected index.</param>
            /// <param name="entryCount">The number of entries.</param>
            /// <param name="texts">The entry labels.</param>
            /// <param name="offsetX">The horizontal offset.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            /// <returns>The created option widget.</returns>
            public OptionWidget AddListWidget( dc.String? mainStr, dc.String? subStr, HlAction<int> onUpdate, int curEntry, int entryCount,
                ArrayObj? texts, Ref<int> offsetX, Flow? parentFlow,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                return Platform.OptionsWidgetUtils.AddListWidget(options, mainStr, subStr, onUpdate, curEntry, entryCount, texts,
                    offsetX, parentFlow, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a slider that snaps to a fixed list of integer values.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="values">The selectable values.</param>
            /// <param name="labels">The value labels.</param>
            /// <param name="onVal">Called with the new value when the slider changes.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="step">The optional step override.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="desc">The description.</param>
            /// <param name="offsetX">The horizontal offset.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            public void AddSliderWidgetStep_Int( dc.String? mainStr, ArrayBytes_Int? values, ArrayObj? labels, HlAction<int> onVal,
                int defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                Platform.OptionsWidgetUtils.AddSliderWidgetStep_Int(options, mainStr, values, labels, onVal, defaultValue, step,
                    parentFlow, desc, offsetX, fileName, lineNumber, methodName);
            }

            /// <summary>
            /// Adds a slider that snaps to a fixed list of floating point values.
            /// </summary>
            /// <param name="mainStr">The main label.</param>
            /// <param name="values">The selectable values.</param>
            /// <param name="labels">The value labels.</param>
            /// <param name="onVal">Called with the new value when the slider changes.</param>
            /// <param name="defaultValue">The initial value.</param>
            /// <param name="step">The optional step override.</param>
            /// <param name="parentFlow">The flow that receives the widget.</param>
            /// <param name="desc">The description.</param>
            /// <param name="offsetX">The horizontal offset.</param>
            /// <param name="fileName">The source file of the caller, filled automatically.</param>
            /// <param name="lineNumber">The source line of the caller, filled automatically.</param>
            /// <param name="methodName">The name of the calling method, filled automatically.</param>
            public void AddSliderWidgetStep_Float( dc.String? mainStr, ArrayBytes_Float? values, ArrayObj? labels, HlAction<double> onVal,
                double defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
                [CallerFilePath] string fileName = "", [CallerLineNumber] int lineNumber = 0, [CallerMemberName] string methodName = "" )
            {
                Platform.OptionsWidgetUtils.AddSliderWidgetStep_Float(options, mainStr, values, labels, onVal, defaultValue, step,
                    parentFlow, desc, offsetX, fileName, lineNumber, methodName);
            }
        }
    }
}

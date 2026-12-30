using dc.h2d;
using dc.hl.types;
using dc.ui;
using HaxeProxy.Runtime;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes the platform-specific option widget constructors of <c>ui.OptionsBase</c>.
    /// </summary>
    public interface IOptionsWidgetUtils
    {
        /// <summary>
        /// Adds a simple option widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="subStr">The sub label.</param>
        /// <param name="onVal">The click callback.</param>
        /// <param name="offsetX">The horizontal offset.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddSimpleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<int> offsetX, Flow? parentFlow, string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds a toggle option widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="subStr">The sub label.</param>
        /// <param name="onVal">Returns the new value when the widget changes.</param>
        /// <param name="defaultValue">The initial value.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddToggleWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlFunc<bool> onVal,
            Ref<bool> defaultValue, Flow? parentFlow, string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds a radio option widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="subStr">The sub label.</param>
        /// <param name="onVal">The click callback.</param>
        /// <param name="defaultValue">The initial value.</param>
        /// <param name="scrollerFlow">The flow that receives the widget.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddRadioWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction onVal,
            Ref<bool> defaultValue, Flow? scrollerFlow, string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds a language selection radio widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="f">The flow that receives the widget.</param>
        /// <param name="label">The label.</param>
        /// <param name="val">The language value.</param>
        /// <param name="disabled">Whether the widget is disabled.</param>
        /// <param name="charset">The charset of the language.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        void AddRadioLangWidget( OptionsBase options, Flow? f, dc.String? label, dc.String? val, bool? disabled,
            dc.String? charset, string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds a gamepad binding widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="f">The flow that receives the widget.</param>
        /// <param name="str">The label.</param>
        /// <param name="action">The action to bind.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        void AddGamepadWidget( OptionsBase options, Flow? f, dc.String? str, int action, string fileName, int lineNumber,
            string methodName );

        /// <summary>
        /// Adds a keyboard binding widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="f">The flow that receives the widget.</param>
        /// <param name="cbmp">The mask that clips the widget.</param>
        /// <param name="str">The label.</param>
        /// <param name="action">The action to bind.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        void AddKeyboardWidget( OptionsBase options, Flow? f, Mask? cbmp, dc.String? str, int action, string fileName,
            int lineNumber, string methodName );

        /// <summary>
        /// Adds a slider option widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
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
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddSliderWidget( OptionsBase options, dc.String? str, HlAction<double> onUpdate, double defaultValue,
            Ref<double> step, Flow? parentFlow, Ref<bool> showPercent, Ref<bool> showRawValue, Ref<double> minValue,
            Ref<double> maxValue, dc.String? button, Ref<int> paddingLeft, string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds an HSV color picker widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="str">The main label.</param>
        /// <param name="subStr">The sub label.</param>
        /// <param name="onVal">Returns the current value.</param>
        /// <param name="enabled">Whether the widget is enabled.</param>
        /// <param name="onUpdate">Called with the new value when the color changes.</param>
        /// <param name="defaultValue">The initial value.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddHSVColorWidget( OptionsBase options, dc.String? str, dc.String? subStr, HlFunc<bool> onVal,
            bool enabled, HlAction<int> onUpdate, int defaultValue, Flow? parentFlow, string fileName, int lineNumber,
            string methodName );

        /// <summary>
        /// Adds a list option widget.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="subStr">The sub label.</param>
        /// <param name="onUpdate">Called with the selected index when the selection changes.</param>
        /// <param name="curEntry">The initial selected index.</param>
        /// <param name="entryCount">The number of entries.</param>
        /// <param name="texts">The entry labels.</param>
        /// <param name="offsetX">The horizontal offset.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        /// <returns>The created option widget.</returns>
        OptionWidget AddListWidget( OptionsBase options, dc.String? mainStr, dc.String? subStr, HlAction<int> onUpdate,
            int curEntry, int entryCount, ArrayObj? texts, Ref<int> offsetX, Flow? parentFlow, string fileName,
            int lineNumber, string methodName );

        /// <summary>
        /// Adds a slider that snaps to a fixed list of integer values.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="values">The selectable values.</param>
        /// <param name="labels">The value labels.</param>
        /// <param name="onVal">Called with the new value when the slider changes.</param>
        /// <param name="defaultValue">The initial value.</param>
        /// <param name="step">The optional step override.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="desc">The description.</param>
        /// <param name="offsetX">The horizontal offset.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        void AddSliderWidgetStep_Int( OptionsBase options, dc.String? mainStr, ArrayBytes_Int? values, ArrayObj? labels,
            HlAction<int> onVal, int defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName );

        /// <summary>
        /// Adds a slider that snaps to a fixed list of floating point values.
        /// </summary>
        /// <param name="options">The options menu that receives the widget.</param>
        /// <param name="mainStr">The main label.</param>
        /// <param name="values">The selectable values.</param>
        /// <param name="labels">The value labels.</param>
        /// <param name="onVal">Called with the new value when the slider changes.</param>
        /// <param name="defaultValue">The initial value.</param>
        /// <param name="step">The optional step override.</param>
        /// <param name="parentFlow">The flow that receives the widget.</param>
        /// <param name="desc">The description.</param>
        /// <param name="offsetX">The horizontal offset.</param>
        /// <param name="fileName">The source file of the caller.</param>
        /// <param name="lineNumber">The source line of the caller.</param>
        /// <param name="methodName">The name of the calling method.</param>
        void AddSliderWidgetStep_Float( OptionsBase options, dc.String? mainStr, ArrayBytes_Float? values, ArrayObj? labels,
            HlAction<double> onVal, double defaultValue, double? step, Flow? parentFlow, dc.String? desc, Ref<int> offsetX,
            string fileName, int lineNumber, string methodName );
    }
}

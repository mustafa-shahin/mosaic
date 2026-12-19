using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.VisualTree;

namespace Mosaic.Desktop.Controls;

// Lets an element glide to its new place when the layout moves it, instead of jumping there.
// A style switches it on by giving the element a time, like the sidebar's sections in Controls.axaml,
// so no element needs animation code of its own.
public static class Glide
{
    // the time the glide takes; an element that never gets one never glides
    public static readonly AttachedProperty<TimeSpan> TimeProperty =
        AvaloniaProperty.RegisterAttached<Visual, TimeSpan>("Time", typeof(Glide));

    // Avalonia's word for the new value, here the new place the layout has just given
    private const string NewPlace = "this.FinalValue";

    // Microsoft's curve for something that is already on the screen and moves: quick at first, slow at the end
    private static readonly Easing Curve = new SplineEasing(0.55, 0.55, 0, 1);

    // each animation is made once and then shared by every element with the same time
    private static readonly Dictionary<(Compositor, TimeSpan), ImplicitAnimationCollection> Animations = [];

    // runs once, before Glide is used for the first time; from then on Avalonia calls the code inside
    // every time an element gets a Time
    static Glide()
    {
        TimeProperty.Changed.AddClassHandler<Visual, TimeSpan>((visual, _) =>
        {
            // removed first, so an element that gets a second time is not started twice
            visual.AttachedToVisualTree -= OnAttached;
            visual.AttachedToVisualTree += OnAttached;

            // an element that is already in a window gets no attached event any more, so it starts here
            if (visual.IsAttachedToVisualTree())
            {
                StartAfterFirstFrame(visual);
            }
        });
    }

    public static TimeSpan GetTime(Visual visual) => visual.GetValue(TimeProperty);

    public static void SetTime(Visual visual, TimeSpan value) => visual.SetValue(TimeProperty, value);

    // the element came into a window, like the sidebar after the sign-in
    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e) =>
        StartAfterFirstFrame((Visual)sender!);

    // waits until the first frame has drawn the element at its place; switched on earlier, every section
    // would glide down from the top of the list when the window opens
    private static void StartAfterFirstFrame(Visual visual)
    {
        // the window the element stands in; outside a window nothing happens
        var window = TopLevel.GetTopLevel(visual);

        // the code given to RequestAnimationFrame runs at the start of the next frame, before the layout gives
        // the element its place; so the first call only reaches that frame, and the second finds the element placed
        window?.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ => Start(visual)));
    }

    // Avalonia keeps a picture of every element on the render thread, a second thread that only draws.
    // From now on, when the layout gives the element a new place, its picture travels there instead of jumping.
    private static void Start(Visual visual)
    {
        var picture = ElementComposition.GetElementVisual(visual);

        // no picture while the element is not in a window
        if (picture is null)
        {
            return;
        }

        picture.ImplicitAnimations = AnimationFor(picture.Compositor, GetTime(visual));
    }

    // the compositor is the part of Avalonia that draws the pictures, and an animation belongs to one compositor
    private static ImplicitAnimationCollection AnimationFor(Compositor compositor, TimeSpan time)
    {
        if (Animations.TryGetValue((compositor, time), out var known))
        {
            return known;
        }

        // Offset is the picture's place with x, y and z, so the animation moves a 3D position
        var offset = compositor.CreateVector3DKeyFrameAnimation();
        offset.Target = nameof(CompositionVisual.Offset);

        // at 1, the end of the time, the picture stands at its new place; it starts from where it stood
        offset.InsertExpressionKeyFrame(1f, NewPlace, Curve);
        offset.Duration = time;

        // "implicit" means the animation starts by itself whenever Offset changes, nobody has to start it
        var animations = compositor.CreateImplicitAnimationCollection();
        animations[nameof(CompositionVisual.Offset)] = offset;

        Animations[(compositor, time)] = animations;

        return animations;
    }
}

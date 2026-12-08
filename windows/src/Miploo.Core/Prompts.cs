namespace Miploo.Core;

/// <summary>The ChatGPT prompts that produce a sprite sheet for each action. English only. Port of
/// <c>Prompts.swift</c>: every literal is the Swift multi-line literal copied verbatim (C# raw literals strip the
/// closing delimiter's indentation as Swift does); line breaks are normalized to <c>\n</c> so a CRLF checkout
/// gives the same text. PromptsTests compares each prompt with the Swift literal read at test time.</summary>
public static class Prompts
{
    /// <summary>One grid sprite sheet holding every action: rows in <c>PetAction.GridOrder</c>,
    /// <c>PetAction.GridFrameCount</c> frames each. Sent with a photo of the pet in a new ChatGPT chat.</summary>
    public static string Grid { get; } = Normalize("""
        Using the attached photo of my pet as the character reference, create one pixel art
        sprite sheet containing eight animations for a desktop pet.

        CHARACTER
        - This must be a faithful portrait of this exact animal, recognizable as the same
          individual: same breed, same fur colors and markings in the same places, same eye
          color and eye shape, same ear shape, same face structure, same body build, same
          tail and fur length.
        - Realistic, natural anatomy and proportions. Do NOT make it chibi, cartoonish,
          baby-like, or simplified. No oversized head, no oversized eyes.
        - The character looks identical and is drawn at the same scale in every frame of
          every row. Only the pose changes.
        - Every body part is fully drawn in every frame: no missing, faded, smeared, or
          merged limbs.

        STYLE
        - Highly detailed, high-end pixel art, like a sprite from a modern indie game.
        - Crisp square pixels with visible pixel structure. No blur, no smooth painterly
          gradients, no vector look.
        - Rich palette: 5 to 6 shades per fur color, with fine fur texture, soft volume
          shading, and subtle highlights. Light source at the top left.
        - Detailed eyes with iris color, pupil, and a small highlight.
        - Thin dark outline in a darker tone of the fur, not pure black.

        LAYOUT
        - Wide landscape image.
        - A grid of exactly 8 rows and 6 columns: 48 frames in total.
        - Each row is one animation, read left to right. All frames are strict side view,
          facing RIGHT.
        - Every frame sits in an equal-sized invisible cell. Clear empty space between
          neighboring frames and between rows. Frames never touch or overlap.
        - Within each row except row 7, all paws rest on the same horizontal baseline.
        - The grid fills the whole image; draw the character as large as the cells allow.

        ROWS, from top to bottom
        1. WALK: natural walking gait, legs clearly alternating, each leg clearly
           separate. Seamless loop.
        2. RUN: full-speed gallop, showing the stretched phase and the gathered phase.
           Seamless loop.
        3. IDLE: standing still on all four legs: gentle breathing, one blink, one small
           ear or tail movement. Paws stay planted. Seamless loop.
        4. SIT: sitting upright on its haunches with front legs straight: gentle breathing,
           one blink, one flick of the tail tip. Seamless loop.
        5. STRETCH: played once, not a loop: neutral standing pose, front body lowers into
           a deep stretch with front legs extended and rear raised, hold, a yawn, back to
           the neutral standing pose.
        6. SLEEP: lying down asleep in the natural sleeping pose of its species, eyes
           closed: slow breathing, body gently rising and falling, one small ear twitch.
           Seamless loop. No "Zzz", no symbols.
        7. FALL: dropping straight down through the air, clearly NOT running: body tilted
           with the head higher than the rear, all four legs hanging down and spread
           apart with paws splayed, tail and ears blown straight up, eyes wide, mouth
           slightly open. Legs paddle slightly from frame to frame. Seamless loop. No
           motion lines, no symbols.
        8. PETTED: sitting and enjoying being stroked by an unseen hand: eyes happily
           closed, head tilted up and leaning into the touch, relaxed open-mouth smile,
           tail wagging from side to side, ears relaxed. Seamless loop. No hand, no
           hearts, no symbols.

        BACKGROUND
        - Solid, flat, pure magenta (#FF00FF) across the entire image.
        - Do not use magenta or pink anywhere on the character.
        - No ground, no shadows, no scenery, no grid lines, no borders, no row labels,
          no frame numbers, no text, no watermark.
        """);

    /// <summary>The first message in a ChatGPT chat, sent together with a photo of the pet.</summary>
    public static string Full(PetAction action)
    {
        var frames = action.ExpectedFrameCount;
        return Normalize($"""
        Using the attached photo of my pet as the character reference, create a pixel art
        sprite sheet for a desktop pet animation.

        CHARACTER
        - This must be a faithful portrait of this exact animal, recognizable as the same
          individual: same breed, same fur colors and markings in the same places, same eye
          color and eye shape, same ear shape, same face structure, same body build, same
          tail and fur length.
        - Realistic, natural anatomy and proportions. Do NOT make it chibi, cartoonish,
          baby-like, or simplified. No oversized head, no oversized eyes.
        - The character must look identical in every frame. Only the pose changes.
        - Every body part is fully drawn in every frame: no missing, faded, smeared, or merged limbs.

        STYLE
        - Highly detailed, high-end pixel art, like a 128x128 sprite from a modern indie
          game, scaled up.
        - Crisp square pixels with visible pixel structure. No blur, no smooth painterly
          gradients, no vector look.
        - Rich palette: 5 to 6 shades per fur color, with fine fur texture, soft volume
          shading, and subtle highlights. Light source at the top left.
        - Detailed eyes with iris color, pupil, and a small highlight.
        - Thin dark outline in a darker tone of the fur, not pure black.

        {AnimationSection(action)}

        LAYOUT
        - Wide landscape image.
        - One single horizontal row of exactly {frames} frames, read left to right.
        - Every frame sits in an equal-sized invisible cell with clear empty space between
          neighbors. Frames never touch or overlap.
        - {PlacementRule(action)}
        - The row of frames spans the full width of the image; draw the character as large as possible while keeping clear gaps between frames.

        BACKGROUND
        - Solid, flat, pure magenta (#FF00FF) across the entire image.
        - Do not use magenta or pink anywhere on the character.
        - No ground, no shadow under the character, no scenery, no grid lines, no borders,
          no frame numbers, no text, no watermark.
        """);
    }

    /// <summary>A later message in the same ChatGPT chat, reusing the character already established.</summary>
    public static string FollowUp(PetAction action)
    {
        var fallPlacement = action == PetAction.Fall ? " " + PlacementRule(PetAction.Fall) : "";
        return Normalize($"""
        Same character, same art style, same character size, same magenta background and the same layout rules as before. Create a new sprite sheet: one single horizontal row of exactly {action.ExpectedFrameCount} frames.{fallPlacement}

        {AnimationSection(action)}
        """);
    }

    /// <summary>What the menu's Copy Prompt copies: the full prompt until something has been imported (no
    /// ChatGPT chat is established yet) or when the user asks for it, otherwise the follow-up.</summary>
    public static string MenuPrompt(PetAction action, bool hasImportedActions, bool fullRequested) =>
        hasImportedActions && !fullRequested ? FollowUp(action) : Full(action);

    /// <summary>Where the character sits in each frame. Fall is in mid-air, so it has no ground baseline.</summary>
    private static string PlacementRule(PetAction action)
    {
        if (action == PetAction.Fall)
        {
            return "The character is the same size in every frame, in mid-air, and stays at the same height in the image across frames.";
        }
        return Normalize("""
        The character is the same size in every frame, and all paws rest on the same
          horizontal baseline.
        """);
    }

    /// <summary>The <c>ANIMATION: &lt;NAME&gt;</c> section describing the motion of one action.</summary>
    private static string AnimationSection(PetAction action)
    {
        var frames = action.ExpectedFrameCount;
        return Normalize(action switch
        {
            PetAction.Walk => $"""
                ANIMATION: WALK CYCLE
                - Strict side view, the animal walks toward the RIGHT with a natural, realistic gait for its species.
                - {frames} frames forming one seamless loop: the last frame flows back into the first.
                - Legs clearly alternate from frame to frame; the tail and head move slightly.
                """,
            PetAction.Run => $"""
                ANIMATION: RUN CYCLE
                - Strict side view, the animal runs toward the RIGHT at full speed with the natural gallop of its species.
                - {frames} frames forming one seamless loop: the last frame flows back into the first.
                - Show both the fully stretched phase and the gathered phase, with the body rising and falling.
                """,
            PetAction.Idle => $"""
                ANIMATION: IDLE
                - Strict side view facing RIGHT, standing still on all four legs.
                - {frames} frames forming one seamless loop: gentle breathing, one blink, one small ear or tail movement.
                - The paws stay planted in exactly the same place in every frame.
                """,
            PetAction.Sit => $"""
                ANIMATION: SIT
                - Strict side view facing RIGHT, sitting upright on its haunches with the front legs straight.
                - {frames} frames forming one seamless loop: gentle breathing, one blink, one flick of the tail tip.
                - The body stays in exactly the same place in every frame.
                """,
            PetAction.Stretch => $"""
                ANIMATION: STRETCH
                - Strict side view facing RIGHT. This animation is played once, it is not a loop.
                - {frames} frames: neutral standing pose, front body lowers into a deep stretch with the front legs extended forward and the rear raised, hold, a yawn, then back up to the neutral standing pose.
                - The first and last frames are the same neutral standing pose.
                """,
            PetAction.Sleep => $"""
                ANIMATION: SLEEP
                - Strict side view facing RIGHT, lying down asleep in the natural sleeping pose of its species, eyes closed.
                - {frames} frames forming one seamless loop: slow breathing with the body gently rising and falling, one small ear twitch.
                - No "Zzz", no symbols, no effects.
                """,
            PetAction.Fall => $"""
                ANIMATION: FALL
                - Strict side view facing RIGHT, dropping straight down through the air, clearly NOT running: body tilted with the head higher than the rear, all four legs hanging down and spread apart with paws splayed, tail and ears blown straight up, eyes wide, mouth slightly open.
                - {frames} frames forming one seamless loop: the legs paddle slightly from frame to frame.
                - No motion lines, no symbols.
                """,
            PetAction.Petted => $"""
                ANIMATION: PETTED
                - Strict side view facing RIGHT, sitting and enjoying being stroked by an unseen hand: eyes happily closed, head tilted up and leaning into the touch, relaxed open-mouth smile, tail wagging from side to side, ears relaxed.
                - {frames} frames forming one seamless loop.
                - No hand, no hearts, no symbols.
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown pet action."),
        });
    }

    private static string Normalize(string text) => text.ReplaceLineEndings("\n");
}

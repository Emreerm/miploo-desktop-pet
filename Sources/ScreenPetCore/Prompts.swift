import Foundation

/// The ChatGPT prompts that produce a sprite sheet for each action.
public enum Prompts {
    /// The first message in a ChatGPT chat, sent together with a photo of the pet.
    public static func full(for action: PetAction) -> String {
        let frames = action.expectedFrameCount
        return """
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

        \(animationSection(for: action))

        LAYOUT
        - Wide landscape image.
        - One single horizontal row of exactly \(frames) frames, read left to right.
        - Every frame sits in an equal-sized invisible cell with clear empty space between
          neighbors. Frames never touch or overlap.
        - The character is the same size in every frame, and all paws rest on the same
          horizontal baseline.
        - The row of frames spans the full width of the image; draw the character as large as possible while keeping clear gaps between frames.

        BACKGROUND
        - Solid, flat, pure magenta (#FF00FF) across the entire image.
        - Do not use magenta or pink anywhere on the character.
        - No ground, no shadow under the character, no scenery, no grid lines, no borders,
          no frame numbers, no text, no watermark.
        """
    }

    /// A later message in the same ChatGPT chat, reusing the character already established.
    public static func followUp(for action: PetAction) -> String {
        """
        Same character, same art style, same character size, same magenta background and the same layout rules as before. Create a new sprite sheet: one single horizontal row of exactly \(action.expectedFrameCount) frames.

        \(animationSection(for: action))
        """
    }

    /// What the menu's Copy Prompt copies: the full prompt until something has been imported
    /// (no ChatGPT chat is established yet) or when the user asks for it, otherwise the follow-up.
    public static func menuPrompt(for action: PetAction, hasImportedActions: Bool, fullRequested: Bool) -> String {
        hasImportedActions && !fullRequested ? followUp(for: action) : full(for: action)
    }

    /// The `ANIMATION: <NAME>` section describing the motion of one action.
    private static func animationSection(for action: PetAction) -> String {
        let frames = action.expectedFrameCount
        switch action {
        case .walk:
            return """
            ANIMATION: WALK CYCLE
            - Strict side view, the animal walks toward the RIGHT with a natural, realistic gait for its species.
            - \(frames) frames forming one seamless loop: the last frame flows back into the first.
            - Legs clearly alternate from frame to frame; the tail and head move slightly.
            """
        case .run:
            return """
            ANIMATION: RUN CYCLE
            - Strict side view, the animal runs toward the RIGHT at full speed with the natural gallop of its species.
            - \(frames) frames forming one seamless loop: the last frame flows back into the first.
            - Show both the fully stretched phase and the gathered phase, with the body rising and falling.
            """
        case .idle:
            return """
            ANIMATION: IDLE
            - Strict side view facing RIGHT, standing still on all four legs.
            - \(frames) frames forming one seamless loop: gentle breathing, one blink, one small ear or tail movement.
            - The paws stay planted in exactly the same place in every frame.
            """
        case .sit:
            return """
            ANIMATION: SIT
            - Strict side view facing RIGHT, sitting upright on its haunches with the front legs straight.
            - \(frames) frames forming one seamless loop: gentle breathing, one blink, one flick of the tail tip.
            - The body stays in exactly the same place in every frame.
            """
        case .stretch:
            return """
            ANIMATION: STRETCH
            - Strict side view facing RIGHT. This animation is played once, it is not a loop.
            - \(frames) frames: neutral standing pose, front body lowers into a deep stretch with the front legs extended forward and the rear raised, hold, a yawn, then back up to the neutral standing pose.
            - The first and last frames are the same neutral standing pose.
            """
        case .sleep:
            return """
            ANIMATION: SLEEP
            - Strict side view facing RIGHT, lying down asleep in the natural sleeping pose of its species, eyes closed.
            - \(frames) frames forming one seamless loop: slow breathing with the body gently rising and falling, one small ear twitch.
            - No "Zzz", no symbols, no effects.
            """
        }
    }
}

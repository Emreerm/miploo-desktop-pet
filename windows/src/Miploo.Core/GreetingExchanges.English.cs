// Generated from Sources/ScreenPetCore/GreetingExchanges+English.swift; do not retype.
// SpeechPoolsParityTests compares the table with the Swift file at test time.
namespace Miploo.Core;

public sealed partial record GreetingExchange
{
    internal static readonly IReadOnlyList<GreetingExchange> English = Array.AsReadOnly([.. EnglishHellos(), .. EnglishChat(), .. EnglishDayParts()]);

    private static GreetingExchange[] EnglishHellos() =>
    [
        Make("hi", "Oh, hi there!", named: "Oh, hi {name}!", reply: "Hey! Fancy meeting you!", namedReply: "Hey, {name}! Fancy that!"),
        Make("look", "Look who's here!", named: "Look, it's {name}!", reply: "Live and in pixels!"),
        Make("going", "How's it going?", named: "{name}! How's it going?", reply: "Pretty paw-some, thanks!"),
        Make("there", "Was looking for you!", named: "{name}, there you are!", reply: "Here I am, all yours!"),
        Make("neighbor", "Hello, neighbor!", named: "Hello, neighbor {name}!", reply: "Howdy, neighbor!", namedReply: "Howdy, {name}!"),
        Make("onthego", "Quick hello on the go!", reply: "Hi! Bye! Places to be!"),
        Make("missed", "I missed you!", named: "{name}! I missed you!", reply: "Missed you more!", namedReply: "Missed you more, {name}!"),
        Make("longtime", "Long time no see!", named: "{name}! Long time no see!", reply: "It's been three minutes!"),
        Make("mood", "How's the mood?", named: "{name}, how's the mood?", reply: "Humming along, thanks!"),
        Make("sharp", "You look sharp today!", named: "{name}, you look sharp!", reply: "Why, thank you, darling!"),
    ];

    private static GreetingExchange[] EnglishChat() =>
    [
        Make("naps", "How many naps today?", named: "{name}, how many naps?", reply: "I lost count at four."),
        Make("snack", "Had any snacks lately?", named: "{name}, had a snack?", reply: "Always room for one more."),
        Make("works", "Our human works so hard.", reply: "Let's nap on their behalf."),
        Make("pointer", "Did you see the pointer?", reply: "Tried to catch it. Failed."),
        Make("edge", "Been to the screen's edge?", reply: "Yep. Nothing past it."),
        Make("fur", "You're shining today!", named: "{name}, you're shining!", reply: "Thanks, I try my best!"),
        Make("tail", "You look extra bouncy!", named: "{name}, so bouncy today!", reply: "Fresh pixels, that's why!"),
        Make("window", "Looked out the window?", named: "{name}, looked outside?", reply: "Something moved out there!"),
        Make("weather", "Nice weather out there?", reply: "Looks lovely from in here."),
        Make("race", "Race you to the corner?", named: "{name}, race you?", reply: "Later. Too comfy now."),
        Make("stroll", "Stroll with me?", named: "{name}, stroll with me?", reply: "In a bit, I'm resting."),
        Make("dream", "What did you dream of?", reply: "A bowl that never empties."),
        Make("icons", "So many icons up there!", reply: "More icons than pets!"),
        Make("keys", "Love that keyboard click.", reply: "Best lullaby there is."),
        Make("warm", "Found a warm spot!", reply: "Scoot over, I'm coming!", namedReply: "Scoot over, {name}!"),
        Make("stretch", "Did you stretch today?", named: "{name}, did you stretch?", reply: "Three times, long ones!"),
        Make("toy", "Seen my toy anywhere?", reply: "Check the trash, ha!"),
        Make("corner", "This corner is mine!", reply: "Plenty of screen to share."),
        Make("bored", "So bored. Any ideas?", reply: "Let's chase the pointer!", namedReply: "Pointer chase, {name}!"),
        Make("cute", "Always this cute?", named: "{name}, always this cute?", reply: "Born this way, sorry!"),
        Make("shh", "Shh, human's focused.", reply: "Tiptoeing past, promise."),
        Make("reading", "What's the human reading?", reply: "Something very long."),
        Make("today", "What did you do today?", named: "{name}, what did you do?", reply: "Yawned. A lot."),
        Make("hide", "Hide and seek?", named: "{name}, hide and seek?", reply: "You hide first!"),
        Make("bump", "Paw bump!", named: "Paw bump, {name}!", reply: "Boop! Bumped."),
        Make("bowl", "Food bowl full today?", reply: "Was full. Now it's empty."),
        Make("whiskers", "You look hungry!", reply: "I smell a snack somewhere."),
    ];

    private static GreetingExchange[] EnglishDayParts() =>
    [
        Make("morning", DayPart.Morning, "Morning! Awake yet?", named: "Morning, {name}! Awake?", reply: "Only half of me is."),
        Make("breakfast", DayPart.Morning, "Had your breakfast?", named: "{name}, had breakfast?", reply: "Licked the bowl clean!"),
        Make("perky", DayPart.Morning, "Why so perky this early?", reply: "The sun hit my nose!"),
        Make("coffee", DayPart.Morning, "Human had coffee yet?", reply: "Sipping it. Wait a bit."),
        Make("meeting", DayPart.Day, "Human's in a meeting.", reply: "Then we whisper."),
        Make("busy", DayPart.Day, "Human's so busy today.", reply: "We're busy too. Napping."),
        Make("daynap", DayPart.Day, "Daytime nap, anyone?", named: "{name}, daytime nap?", reply: "Already started mine."),
        Make("workday", DayPart.Day, "Still the workday, huh?", named: "{name}, still working?", reply: "Not over yet. Patience."),
        Make("evening", DayPart.Evening, "Good evening!", named: "Evening, {name}!", reply: "Evening! Cozy, isn't it?"),
        Make("dinner", DayPart.Evening, "Smell that? Dinner!", reply: "My nose noticed first!"),
        Make("done", DayPart.Evening, "Human done working?", reply: "Almost. It's evening now."),
        Make("yourday", DayPart.Evening, "How was your day?", named: "{name}, how was your day?", reply: "Ate, napped, ate again!"),
        Make("stillup", DayPart.Night, "You're up too?", named: "{name}, still up?", reply: "Waiting up for the human."),
        Make("latewalk", DayPart.Night, "Late-night stroll?", reply: "Under the moonlight, yes."),
        Make("awake", DayPart.Night, "Human's still awake!", reply: "And they tell ME to sleep!"),
        Make("yawn", DayPart.Night, "I'm yawning. You too?", named: "{name}, I'm yawning…", reply: "Now I am. Thanks a lot."),
    ];
}

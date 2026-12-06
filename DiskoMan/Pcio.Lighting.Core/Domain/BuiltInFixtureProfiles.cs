using System.Collections.ObjectModel;

namespace Pcio.Lighting.Core.Domain;

public static class BuiltInFixtureProfiles
{
    public static ObservableCollection<FixtureProfile> Create() =>
    [
        new FixtureProfile("qtx-par-100-three-channel", "QTX PAR-100", "QTX", "PAR-100", "3-channel",
        [
            new(0, "Red", "Red LED intensity"),
            new(1, "Green", "Green LED intensity"),
            new(2, "Blue", "Blue LED intensity")
        ], redOffset: 0, greenOffset: 1, blueOffset: 2),
        new FixtureProfile("qtx-par-100-seven-channel", "QTX PAR-100", "QTX", "PAR-100", "7-channel",
        [
            new(0, "Red", "Red LED intensity"),
            new(1, "Green", "Green LED intensity"),
            new(2, "Blue", "Blue LED intensity"),
            new(3, "Master dimmer", "Overall output intensity"),
            new(4, "Strobe", "Strobe speed", new(0, 7, "Off"), new(8, 99, "Slow → fast"), new(100, 149, "Fast → slow"), new(150, 199, "Fade in"), new(200, 245, "Fade out"), new(246, 255, "Fast strobe")),
            new(5, "Auto mode", "Auto / sound control", new(0, 7, "Off"), new(8, 199, "Auto"), new(200, 255, "Sound active")),
            new(6, "Program speed", "Auto program speed", new(0, 7, "Not applicable"), new(8, 199, "Slow → fast"), new(200, 255, "Sound activation"))
        ], dimmerOffset: 3, redOffset: 0, greenOffset: 1, blueOffset: 2),
        new FixtureProfile("eurolite-tmh-13-nine-channel", "Eurolite TMH-13", "Eurolite", "LED TMH-13", "9-channel",
        CreateTmhChannels(false), dimmerOffset: 5),
        new FixtureProfile("eurolite-tmh-13-eleven-channel", "Eurolite TMH-13", "Eurolite", "LED TMH-13", "11-channel",
        CreateTmhChannels(true), dimmerOffset: 7),
        new FixtureProfile("qtx-tetra-eleven-channel", "QTX Tetra", "QTX", "Tetra", "11-channel", CreateTetraChannels())
    ];

    private static IReadOnlyList<DmxChannelDefinition> CreateTmhChannels(bool fine)
    {
        var color = new DmxChannelDefinition(fine ? 4 : 2, "Colour wheel", "Colour selection and rainbow speed",
            new(0, 9, "White"), new(10, 19, "Red"), new(20, 29, "Green"), new(30, 39, "Blue"),
            new(40, 49, "Yellow"), new(50, 59, "Light blue"), new(60, 69, "Orange"), new(70, 79, "Magenta"),
            new(80, 89, "Magenta / orange"), new(90, 99, "Orange / light blue"), new(100, 109, "Light blue / yellow"),
            new(110, 119, "Yellow / blue"), new(120, 129, "Blue / green"), new(130, 139, "Green / red"),
            new(140, 255, "Rainbow · increasing speed"));
        var gobo = new DmxChannelDefinition(fine ? 5 : 3, "Gobo", "Static gobos, shake and rotation",
            new(0, 7, "Open"), new(8, 15, "Gobo 1"), new(16, 23, "Gobo 2"), new(24, 31, "Gobo 3"),
            new(32, 39, "Gobo 4"), new(40, 47, "Gobo 5"), new(48, 55, "Gobo 6"), new(56, 63, "Gobo 7"),
            new(64, 71, "Open"), new(72, 79, "Gobo 1 shake"), new(80, 87, "Gobo 2 shake"),
            new(88, 95, "Gobo 3 shake"), new(96, 103, "Gobo 4 shake"), new(104, 111, "Gobo 5 shake"),
            new(112, 119, "Gobo 6 shake"), new(120, 127, "Gobo 7 shake"), new(128, 255, "Gobo rotation · faster"));

        if (fine)
        {
            return
            [
                new(0, "Pan", "Horizontal movement · coarse"), new(1, "Pan fine", "Horizontal movement · fine"),
                new(2, "Tilt", "Vertical movement · coarse"), new(3, "Tilt fine", "Vertical movement · fine"), color, gobo,
                new(6, "Strobe", "Strobe effect", new(0, 9, "Off"), new(10, 249, "Increasing speed"), new(250, 255, "Off")),
                new(7, "Dimmer", "Light intensity"), new(8, "Pan / tilt speed", "Movement speed"),
                new(9, "Internal program", "Auto / sound program", new(0, 59, "Off"), new(60, 159, "Internal program"), new(160, 255, "Sound control")),
                new(10, "Special function", "Movement / reset", new(0, 20, "No function"), new(21, 100, "Pan movement"), new(101, 200, "Tilt movement"), new(201, 249, "Pan and tilt movement"), new(250, 255, "Reset"))
            ];
        }

        return
        [
            new(0, "Pan", "Horizontal movement"), new(1, "Tilt", "Vertical movement"), color, gobo,
            new(4, "Strobe", "Strobe effect", new(0, 9, "Off"), new(10, 249, "Increasing speed"), new(250, 255, "Off")),
            new(5, "Dimmer", "Light intensity"), new(6, "Pan / tilt speed", "Movement speed"),
            new(7, "Internal program", "Auto / sound program", new(0, 59, "Off"), new(60, 159, "Internal program"), new(160, 255, "Sound control")),
            new(8, "Special function", "Movement / reset", new(0, 20, "No function"), new(21, 100, "Pan movement"), new(101, 200, "Tilt movement"), new(201, 249, "Pan and tilt movement"), new(250, 255, "Reset"))
        ];
    }

    private static IReadOnlyList<DmxChannelDefinition> CreateTetraChannels() =>
    [
        new(0, "Water wave colour", "Water-wave LED colour", new(0, 24, "Off"), new(25, 40, "Red"), new(41, 56, "Green"), new(57, 72, "Blue"), new(73, 88, "White"), new(89, 104, "Red + green"), new(105, 120, "Blue + white"), new(121, 136, "Blue + green"), new(137, 152, "Red + green + blue"), new(153, 168, "Blue + purple"), new(169, 184, "Green + white"), new(185, 200, "Blue + green + purple"), new(201, 216, "Red + green + white"), new(217, 232, "Blue + purple + white"), new(233, 248, "Blue + green + white"), new(249, 255, "Blue + green + purple + white")),
        new(1, "White LED", "White LED", new(0, 9, "Off"), new(10, 255, "On")),
        new(2, "Fireball", "Fireball colour", new(0, 9, "Off"), new(10, 44, "Red"), new(45, 79, "Green"), new(80, 114, "Blue"), new(115, 149, "Red + green"), new(150, 184, "Green + blue"), new(185, 219, "Red + blue"), new(220, 255, "Red + green + blue")),
        new(3, "Laser", "Laser colour", new(0, 9, "Off"), new(10, 99, "Red"), new(100, 199, "Green"), new(200, 255, "Red + green")),
        new(4, "UV", "UV LED", new(0, 9, "Off"), new(10, 255, "On")),
        new(5, "Effect selection", "Select effect combination", new(0, 7, "All effects"), new(8, 255, "Effect combination")),
        new(6, "Strobe", "Strobe speed", new(0, 9, "Off"), new(10, 255, "Fast → slow")),
        new(7, "Water-wave motor", "Water-wave motor speed", new(0, 9, "Off"), new(10, 255, "Fast → slow")),
        new(8, "Fireball motor", "Fireball motor speed", new(0, 9, "Off"), new(10, 255, "Fast → slow")),
        new(9, "Laser motor", "Laser motor direction and speed", new(0, 9, "Off"), new(10, 127, "Clockwise · fast → slow"), new(128, 255, "Anticlockwise · slow → fast")),
        new(10, "Program", "Manual / auto / sound program", new(0, 50, "Manual"), new(51, 150, "Auto program 1"), new(151, 200, "Auto program 2"), new(201, 250, "Sound program 1"), new(251, 255, "Sound program 2"))
    ];
}

namespace EventViewerX;

/// <summary>
/// Identifies the type of network access server port from the RADIUS NAS-Port-Type attribute.
/// </summary>
public enum NasPortType {
    /// <summary>Asynchronous serial.</summary>
    Async = 0,
    /// <summary>Synchronous serial.</summary>
    Sync = 1,
    /// <summary>ISDN.</summary>
    ISDN = 2,
    /// <summary>ISDN V.120.</summary>
    ISDNV120 = 3,
    /// <summary>ISDN V.110.</summary>
    ISDNV110 = 4,
    /// <summary>Virtual (no physical port).</summary>
    Virtual = 5,
    /// <summary>PIAFS.</summary>
    PIAFS = 6,
    /// <summary>HDLC clear channel.</summary>
    HdlcClearChannel = 7,
    /// <summary>X.25.</summary>
    X25 = 8,
    /// <summary>X.75.</summary>
    X75 = 9,
    /// <summary>Group 3 Fax.</summary>
    G3Fax = 10,
    /// <summary>SDSL.</summary>
    SDSL = 11,
    /// <summary>ADSL (CAP).</summary>
    ADSLCAP = 12,
    /// <summary>ADSL (DMT).</summary>
    ADSLDMT = 13,
    /// <summary>IDSL.</summary>
    IDSL = 14,
    /// <summary>Ethernet.</summary>
    Ethernet = 15,
    /// <summary>xDSL (other).</summary>
    XDSL = 16,
    /// <summary>Cable modem.</summary>
    Cable = 17,
    /// <summary>Wireless (unspecified).</summary>
    WirelessOther = 18,
    /// <summary>Wireless 802.11.</summary>
    WirelessIEEE80211 = 19,
    /// <summary>Token Ring.</summary>
    TokenRing = 20,
    /// <summary>FDDI.</summary>
    FDDI = 21,
    /// <summary>Wireless CDMA.</summary>
    WirelessCDMA = 22,
    /// <summary>Wireless UMTS.</summary>
    WirelessUMTS = 23,
    /// <summary>Wireless 1xEV.</summary>
    Wireless1XEV = 24,
    /// <summary>Inter-access point protocol.</summary>
    IAPP = 25,
    /// <summary>Fiber to the premises.</summary>
    FTTP = 26,
    /// <summary>Wireless 802.16 (WiMAX).</summary>
    WirelessIEEE80216 = 27,
    /// <summary>Wireless 802.20.</summary>
    WirelessIEEE80220 = 28,
    /// <summary>Wireless 802.22.</summary>
    WirelessIEEE80222 = 29,
    /// <summary>PPP over ATM.</summary>
    PPPoA = 30,
    /// <summary>PPP over Ethernet over ATM.</summary>
    PPPoEoA = 31,
    /// <summary>PPP over Ethernet over Ethernet.</summary>
    PPPoEoE = 32,
    /// <summary>PPP over Ethernet over VLAN.</summary>
    PPPoEoVLAN = 33,
    /// <summary>PPP over Ethernet over IEEE 802.1QinQ.</summary>
    PPPoEoQinQ = 34,
    /// <summary>Passive optical network.</summary>
    XPON = 35,
    /// <summary>Wireless XGP.</summary>
    WirelessXGP = 36,
    /// <summary>The registry has no number for CDPD, so no event has this value.</summary>
    [Obsolete("No NAS port type has this name. Number 23 is WirelessUMTS.")]
    WirelessCDPD = -1,
    /// <summary>The registry has no number for iDEN, so no event has this value.</summary>
    [Obsolete("No NAS port type has this name. Number 24 is Wireless1XEV.")]
    WirelessIDEN = -2
}

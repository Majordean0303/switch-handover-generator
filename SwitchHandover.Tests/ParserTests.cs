using ClosedXML.Excel;
using SwitchHandover.Core.Parsers;
using SwitchHandover.Core.Services;
using Xunit;

namespace SwitchHandover.Tests;

public class ParserTests
{
    private const string SampleLog = """
        Backup Date: 2026-09-07 18:35:02.893062
        Device IP: 10.30.128.3
        Device Type: Switch
        Protocol: SSH
        ==================================================

        ==============================
        Command: show version
        ==============================
        Cisco IOS XE Software, Version 17.15.04
        Switch Ports Model                     SW Version            Mode
        ------ ----- -----                     ----------            ----
        *    1 28    C9200L-24P-4G             17.15.04              INSTALL
             2 28    C9200L-24P-4G             17.15.04              INSTALL
             3 28    C9200L-24P-4G             17.15.04              INSTALL

        Base Ethernet MAC Address          : ec:dd:24:42:f7:80
        Model Number                       : C9200L-24P-4G
        System Serial Number               : FVH292834YQ

        Base Ethernet MAC Address          : f0:03:bc:be:51:80
        Model Number                       : C9200L-24P-4G
        System Serial Number               : FVH292833SA

        Base Ethernet MAC Address          : f0:03:bc:bf:82:80
        Model Number                       : C9200L-24P-4G
        System Serial Number               : FVH2928352W

        uptime is 2 days, 2 hours, 42 minutes

        ==============================
        Command: show inventory
        ==============================
        NAME: "Switch 1 - GigabitEthernet1/1/1", DESCR: "1000BaseLX SFP"
        PID: GLC-LH-SMD          , VID: V02  , SN: FNS29270XP4

        NAME: "Switch 3 - Gi3/1/1", DESCR: "1000BaseLX SFP"
        PID: GLC-LH-SMD          , VID: V02  , SN: FNS292710M1

        ==============================
        Command: show ip interface brief
        ==============================
        Interface              IP-Address      OK? Method Status                Protocol
        GigabitEthernet1/1/1   unassigned      YES unset  up                    up      
        GigabitEthernet3/1/1   unassigned      YES unset  up                    up      
        GigabitEthernet3/1/2   unassigned      YES unset  down                  down    
        """;

    [Fact]
    public void TestSwitchDetailsParsing()
    {
        var parser = new SwitchHandoverParser(SampleLog, "TestLoc", "DC");
        var details = parser.ParseSwitchDetails();

        Assert.Equal(3, details.Count);
        Assert.Equal("FVH292834YQ", details[0].SrNo);
        Assert.Equal("FVH292833SA", details[1].SrNo);
        Assert.Equal("FVH2928352W", details[2].SrNo);
        Assert.Equal("17.15.04", details[0].FirmwareVersion);
        Assert.Equal("10.30.128.3", details[0].IpAddress);
        Assert.Equal("Active", details[0].StackRole);
        Assert.Equal("Member", details[1].StackRole);
        Assert.Equal("INSTALL", details[0].BootMode);
        Assert.Equal("28", details[0].TotalPorts);
    }

    [Fact]
    public void TestSfpInventoryInUseNormalization()
    {
        var parser = new SwitchHandoverParser(SampleLog, "TestLoc", "DC");
        var sfps = parser.ParseSfpInventory();

        Assert.Equal(2, sfps.Count);
        // Both Gi1/1/1 and Gi3/1/1 have status 'up', so In Use should be 'Yes'
        Assert.Equal("Yes", sfps[0].InUse);
        Assert.Equal("Yes", sfps[1].InUse);
    }

    [Fact]
    public void TestSfpInUseFromInterfacesStatus()
    {
        const string log = """
            hostname SW-OPTICS
            ==============================
            Command: show inventory
            ==============================
            NAME: "TenGigabitEthernet1/1/1", DESCR: "SFP-10GBase-SR"
            PID: SFP-10G-SR , VID: V03 , SN: AVD11111111
            NAME: "FortyGigabitEthernet1/1/2", DESCR: "QSFP 40G SR"
            PID: QSFP-40G-SR4 , VID: V01 , SN: AVD22222222
            ==============================
            Command: show interfaces status
            ==============================
            Port      Name   Status       Vlan  Duplex Speed Type
            Te1/1/1   Uplink connected    trunk a-full a-10G SFP-10GBase-SR
            Fo1/1/2   Spare  notconnect   1     auto   auto  QSFP-40G-SR4
            """;

        var parser = new SwitchHandoverParser(log, "Site1", "Branch");
        var sfps = parser.ParseSfpInventory();

        Assert.Equal(2, sfps.Count);
        Assert.Equal("Yes", sfps[0].InUse);
        Assert.Equal("No", sfps[1].InUse);
    }

    [Fact]
    public void TestAPHandoverParsing()
    {
        const string apLog = """
            Backup Date: 2026-09-07 18:37:12.375136
            Device IP: 10.30.128.49
            Device Type: AP
            Protocol: SSH
            ==============================
            Command: show run
            ==============================
            AP Name                    : JSW-NGR-CCR-AP5
            AP Running Image           : 17.12.04.22
            Default Gateway            : 10.30.128.1
            ==============================
            Command: show interfaces wired 0
            ==============================
            wired0    Link encap:Ethernet  HWaddr 44:C2:0C:0A:5A:E8  
                      inet addr: 10.30.128.49
            ==============================
            Command: show inventory
            ==============================
            NAME: C9120AX, DESCR: Cisco Catalyst 9120AX Series
            PID: C9120AXI-D , VID: V08, SN: FVT2932L61V
            """;

        var apParser = new APHandoverParser(apLog, "Factory", "Branch");
        var details = apParser.ParseDeviceDetails();

        Assert.Single(details);
        Assert.Equal("JSW-NGR-CCR-AP5", details[0].Hostname);
        Assert.Equal("10.30.128.49", details[0].IpAddress);
        Assert.Equal("44:C2:0C:0A:5A:E8", details[0].MacAddress);
        Assert.Equal("C9120AXI-D", details[0].Model);
        Assert.Equal("FVT2932L61V", details[0].SrNo);
        Assert.Equal("17.12.04.22", details[0].FirmwareVersion);
        Assert.Equal("10.30.128.1", details[0].DefaultGateway);
        Assert.Equal("AP", details[0].DeviceType);
    }

    [Fact]
    public void TestNoIpRoutingDoesNotClassifyAsCoreAndSkipsEmptyVlan1()
    {
        const string log = """
            hostname ACC-SW-02
            no ip routing
            !
            interface Vlan1
             no ip address
             shutdown
            !
            interface Vlan20
             description Management_SVI
             ip address 10.20.0.5 255.255.255.0
            !
            interface GigabitEthernet1/0/1
             description User_PC
             switchport mode access
             switchport access vlan 20
             switchport voice vlan 30
            !
            interface TenGigabitEthernet1/1/1
             description To_Firewall_LLDP
             switchport mode trunk
             switchport trunk allowed vlan 20,30,40
            !
            ==============================
            Command: show lldp neighbors detail
            ==============================
            Local Intf: Te1/1/1
            Chassis id: 0011.2233.4455
            Port id: port1
            System Name: FW-EDGE-01
            Management Address:
                IP: 10.20.0.1
            """;

        var parser = new SwitchHandoverParser(log, "HQ", "Branch");
        var details = parser.ParseSwitchDetails();
        Assert.Single(details);
        Assert.Equal("L2 / Access Switch", details[0].DeviceType);
        Assert.Equal("10.20.0.5", details[0].IpAddress);

        var allPorts = parser.ParsePortMapping(true);
        Assert.Equal(2, allPorts.Count);
        var accessPort = allPorts.Single(p => p.PortNo == "Gig 1/0/1");
        Assert.Equal("Access", accessPort.DeviceType);
        Assert.Equal("20", accessPort.VlanId);
        Assert.Equal("30", accessPort.VoiceVlan);

        var trunkPort = allPorts.Single(p => p.PortNo == "Te 1/1/1");
        Assert.Equal("Trunk", trunkPort.Mode);
        Assert.Equal("20,30,40", trunkPort.VlanId);
        Assert.Equal("FW-EDGE-01", trunkPort.NeighbourHostname);
        Assert.Equal("port1", trunkPort.NeighbourPortNo);
        Assert.Equal("10.20.0.1", trunkPort.NeighbourDeviceIp);
    }

    [Fact]
    public void TestVlansPortChannelsCapacityAndHealthAuditUseCases()
    {
        const string log = """
            hostname DIST-SW-01
            ip routing
            !
            vlan 10
             name USERS
            vlan 20
             name VOICE
            !
            interface Vlan10
             ip address 10.10.10.2 255.255.255.0
             ip helper-address 10.10.0.100
             standby 10 ip 10.10.10.1
            !
            interface Port-channel5
             description Uplink_Bundle
             switchport mode trunk
             switchport trunk allowed vlan 10,20
            !
            interface GigabitEthernet1/0/1
             switchport access vlan 10
            !
            interface GigabitEthernet1/0/2
             channel-group 5 mode active
            !
            ==============================
            Command: show interfaces status
            ==============================
            Port      Name   Status       Vlan  Duplex Speed Type
            Gi1/0/1   Break  err-disabled 10    a-half 100   10/100/1000BaseTX
            Gi1/0/2   Uplink connected    trunk a-full 1000  1000BaseLX
            ==============================
            Command: show cdp neighbors detail
            ==============================
            Device ID: CORE-SW-99
            IP address: 10.10.0.1
            Capabilities: Router Switch
            Interface: GigabitEthernet1/0/2, Port ID (outgoing port): TwentyFiveGigE1/0/1
            """;

        string tempFile = Path.Combine(Path.GetTempPath(), $"test_usecases_{Guid.NewGuid():N}.txt");
        string tempExcel = Path.Combine(Path.GetTempPath(), $"test_full_{Guid.NewGuid():N}.xlsx");
        try
        {
            File.WriteAllText(tempFile, log);
            var analysis = HandoverAnalysis.FromFiles([tempFile], new("Campus", "DC"));

            // 1. VLANs & Subnets
            Assert.Equal(2, analysis.Vlans.Count);
            var vlan10 = analysis.Vlans.Single(v => v.VlanId == "10");
            Assert.Equal("USERS", vlan10.VlanName);
            Assert.Equal("10.10.10.2", vlan10.SviIpAddress);
            Assert.Equal("255.255.255.0", vlan10.SubnetMask);
            Assert.Equal("10.10.10.1", vlan10.GatewayVip);
            Assert.Equal("10.10.0.100", vlan10.DhcpHelpers);

            // 2. Port-Channels
            var pc = Assert.Single(analysis.PortChannels);
            Assert.Equal("Po5", pc.BundleId);
            Assert.Equal("active", pc.ProtocolMode);
            Assert.Equal("10,20", pc.VlanId);
            Assert.Equal(1, pc.MemberCount);
            Assert.Equal("CORE-SW-99", pc.PeerHostname);

            // 3. Port Capacity
            var cap = Assert.Single(analysis.Capacities);
            Assert.Equal(2, cap.TotalPhysicalPorts);
            Assert.Equal(1, cap.ConnectedUpPorts);
            Assert.Equal(1, cap.ErrDisabledPorts);
            Assert.Equal("50.0%", cap.UtilizationPercent);

            // 4. Health Audit
            Assert.Contains(analysis.AuditFindings, a => a.Severity == "Critical" && a.Target == "Gig 1/0/1");
            Assert.Contains(analysis.AuditFindings, a => a.Finding.Contains("half-duplex"));
            Assert.Contains(analysis.AuditFindings, a => a.Category == "Topology" && a.Target == "CORE-SW-99");

            // 5. Full Excel & CSV generation
            analysis.ExportExcel(tempExcel, "full");
            using var wb = new XLWorkbook(tempExcel);
            Assert.Contains("VLAN & Subnets", wb.Worksheets.Select(w => w.Name));
            Assert.Contains("Port Capacity", wb.Worksheets.Select(w => w.Name));
            Assert.Contains("Port-Channels", wb.Worksheets.Select(w => w.Name));
            Assert.Contains("Health Audit", wb.Worksheets.Select(w => w.Name));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            if (File.Exists(tempExcel)) File.Delete(tempExcel);
        }
    }
}

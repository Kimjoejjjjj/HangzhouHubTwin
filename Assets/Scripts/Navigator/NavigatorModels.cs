using System;
using System.Collections.Generic;
using HubTwin.Guidance;
using UnityEngine;

namespace HubTwin.Navigator
{
    [Serializable]
    public class NavigatorPlan
    {
        public string planId;
        public string title;
        public string tag;
        public string startNodeId;
        public string endNodeId;
        public float distanceMeters;
        public int estimatedMinutes;
        public float avgDensity;
        public string summary;
        public string advice;
        public string routeMode;
        public Color themeColor;
        public GuidanceRouteResult routeResult;
    }

    public class NavigatorResponse
    {
        public string queryText;
        public string voiceGreeting;
        public string modeUsed;
        public bool isOnlineSuccess;
        public float elapsedSeconds;
        public string errorDetail;
        public readonly List<NavigatorPlan> Plans = new List<NavigatorPlan>();
    }
}

using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace UniStayDesktop.Controls;

public static class EChartHelper
{
    public static Uri CreateGroupedBarChartUri(
        string fileName,
        string[] labels,
        string series1Name, double[] series1Data, string series1Color,
        string series2Name, double[] series2Data, string series2Color,
        bool isDark = false)
    {
        var option = new
        {
            backgroundColor = "transparent",
            textStyle = new { fontFamily = "JetBrains Mono, Consolas, monospace", color = isDark ? "#D4D4D8" : "#52525B", fontSize = 11 },
            tooltip = new { trigger = "axis", axisPointer = new { type = "shadow" } },
            legend = new { bottom = 0, itemWidth = 10, itemHeight = 10, textStyle = new { color = isDark ? "#A1A1AA" : "#71717A", fontSize = 11 } },
            grid = new { left = 8, right = 8, top = 14, bottom = 28, containLabel = true },
            xAxis = new
            {
                type = "category",
                data = labels,
                axisLine = new { lineStyle = new { color = isDark ? "#27272A" : "#E4E4E7" } },
                axisTick = new { show = false },
                axisLabel = new { fontSize = 10 }
            },
            yAxis = new
            {
                type = "value",
                splitLine = new { lineStyle = new { type = "dashed", color = isDark ? "#27272A" : "#F1F2F0" } },
                axisLabel = new { fontSize = 10 }
            },
            series = new object[]
            {
                new { name = series1Name, type = "bar", barMaxWidth = 16, itemStyle = new { color = series1Color, borderRadius = new[] { 4, 4, 0, 0 } }, data = series1Data },
                new { name = series2Name, type = "bar", barMaxWidth = 16, itemStyle = new { color = series2Color, borderRadius = new[] { 4, 4, 0, 0 } }, data = series2Data }
            }
        };

        return WriteChartHtml(fileName, option, isDark);
    }

    public static Uri CreateLineChartUri(
        string fileName,
        string[] labels,
        string seriesName, double[] data, string lineColor,
        bool isDark = false)
    {
        var option = new
        {
            backgroundColor = "transparent",
            textStyle = new { fontFamily = "JetBrains Mono, Consolas, monospace", color = isDark ? "#D4D4D8" : "#52525B", fontSize = 11 },
            tooltip = new { trigger = "axis" },
            grid = new { left = 8, right = 12, top = 14, bottom = 20, containLabel = true },
            xAxis = new
            {
                type = "category",
                data = labels,
                axisLine = new { lineStyle = new { color = isDark ? "#27272A" : "#E4E4E7" } },
                axisTick = new { show = false },
                axisLabel = new { fontSize = 10 }
            },
            yAxis = new
            {
                type = "value",
                splitLine = new { lineStyle = new { type = "dashed", color = isDark ? "#27272A" : "#F1F2F0" } },
                axisLabel = new { fontSize = 10 }
            },
            series = new object[]
            {
                new
                {
                    name = seriesName,
                    type = "line",
                    smooth = true,
                    symbol = "circle",
                    symbolSize = 7,
                    itemStyle = new { color = lineColor },
                    lineStyle = new { width = 2.5, color = lineColor },
                    areaStyle = new { color = isDark ? "rgba(242,168,41,0.16)" : "rgba(242,168,41,0.14)" },
                    data
                }
            }
        };

        return WriteChartHtml(fileName, option, isDark);
    }

    private static Uri WriteChartHtml(string fileName, object option, bool isDark)
    {
        var json = JsonSerializer.Serialize(option);
        var bg = isDark ? "#18181B" : "#FFFFFF";
        var html = $@"<!DOCTYPE html>
<html>
<head>
<meta charset=""utf-8""/>
<style>
  html, body, #chart {{ width: 100%; height: 100%; margin: 0; padding: 0; overflow: hidden; background: {bg}; }}
</style>
<script src=""https://cdn.jsdelivr.net/npm/echarts@5.5.1/dist/echarts.min.js""></script>
</head>
<body>
  <div id=""chart""></div>
  <script>
    const chart = echarts.init(document.getElementById('chart'));
    chart.setOption({json});
    window.addEventListener('resize', () => chart.resize());
  </script>
</body>
</html>";

        var dir = Path.Combine(Path.GetTempPath(), "UniStayECharts");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, html, Encoding.UTF8);
        return new Uri(path);
    }
}

